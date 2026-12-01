using System.Diagnostics;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Validation;

namespace Zarek.AutoClicker.Engine.Autoclicker;

public sealed class AutomationEngine(
    Func<ISessionClock> clockFactory, IInputOutput output, ICursorControl cursor)
{
    private readonly object gate = new();
    private EngineSnapshot snapshot = new(EngineState.Idle);
    private CancellationTokenSource? cancellation;
    private Task worker = Task.CompletedTask;
    private StopReason requested;
    private long sessionTimestamp;
    private int physicalOwner;

    public EngineSnapshot Snapshot
    {
        get
        {
            lock (gate)
                return cancellation is null ? snapshot : snapshot with { Elapsed = Stopwatch.GetElapsedTime(sessionTimestamp) };
        }
    }

    public bool Start(AutomationOptions options, ISessionSafety safety, long doubleClickWindowUs)
    {
        lock (gate)
        {
            if (cancellation is not null)
                return false;
            var error = AutomationRules.Validate(options, doubleClickWindowUs);
            if (error is not null || !safety.Available)
            {
                snapshot = new(EngineState.Faulted, Error: error ?? "La parada de emergencia no está disponible.");
                return false;
            }

            requested = StopReason.None;
            Volatile.Write(ref physicalOwner, 0);
            var session = new CancellationTokenSource();
            cancellation = session;
            sessionTimestamp = Stopwatch.GetTimestamp();
            snapshot = new(EngineState.Armed, TargetHz: 1_000_000d / options.IntervalUs);
            worker = Task.Factory.StartNew(() => Run(options, safety, session), CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return true;
        }
    }

    public Task Stop(StopReason reason = StopReason.Requested)
    {
        lock (gate)
        {
            if (cancellation is not null)
            {
                if (requested == StopReason.None || reason == StopReason.Emergency ||
                    reason == StopReason.Safety && requested != StopReason.Emergency)
                    requested = reason;
                snapshot = snapshot with { State = EngineState.Stopping };
                cancellation.Cancel();
            }
            return worker;
        }
    }

    public void StopForPhysicalInput()
    {
        lock (gate)
        {
            if (cancellation is null)
                return;
            Volatile.Write(ref physicalOwner, 1);
            _ = Stop(StopReason.PhysicalConflict);
        }
    }

    private void Run(AutomationOptions options, ISessionSafety safety, CancellationTokenSource session)
    {
        var terminal = StopReason.Completed;
        string? error = null;
        int? windowsCode = null;
        try
        {
            using var clock = clockFactory();
            var token = session.Token;
            var due = clock.NowUs + options.DelayUs;
            Wait(due, clock, safety, token);
            var mouse = options.Output.Kind == InputKind.Mouse;
            var fixedPosition = options.Output.IsPointer && options.Position == PositionMode.Fixed;
            if (fixedPosition && !cursor.Contains(options.Point))
                throw new InvalidOperationException("La posición fija está fuera de los monitores activos.");
            using var confinement = fixedPosition && options.LockCursor ? cursor.Confine(options.Point, Verify) : null;
            var start = clock.NowUs;
            var limit = options.LimitUs == 0 ? long.MaxValue : start + options.LimitUs;
            Mark(state: EngineState.Running);
            long? first = null;
            long actions = 0;
            long scheduled = start;
            while (options.Repeat != RepeatMode.Count || actions < options.Count)
            {
                Wait(Math.Min(scheduled, limit), clock, safety, token, confinement);
                var now = clock.NowUs;
                if (now >= limit)
                    break;

                if (fixedPosition && !options.LockCursor)
                    cursor.Move(options.Point);
                var doubleClick = mouse && options.DoubleClick;
                var began = clock.NowUs;
                if (!Pulse())
                    break;
                if (doubleClick)
                {
                    Wait(Math.Min(clock.NowUs + AutomationRules.DoubleGapUs, limit), clock, safety, token, confinement);
                    if (clock.NowUs >= limit)
                        break;
                    if (fixedPosition && !options.LockCursor)
                        cursor.Move(options.Point);
                    if (!Pulse())
                        break;
                }

                first ??= began;
                actions++;
                var measuredHz = actions > 1 && began > first.Value
                    ? (actions - 1) * 1_000_000d / (began - first.Value) : 0;
                Mark(actions: actions, hz: measuredHz);

                // Mantener la cadencia monotónica. Si hay retraso considerable o no
                // cabe la siguiente acción, reanudar desde el último comienzo real.
                scheduled += options.IntervalUs;
                if (scheduled < began + options.IntervalUs * 3 / 4 || scheduled < clock.NowUs)
                    scheduled = Math.Max(began + options.IntervalUs, clock.NowUs);
            }

            if (clock.NowUs >= limit)
                terminal = StopReason.Limit;

            void Verify()
            {
                token.ThrowIfCancellationRequested();
                safety.Verify();
            }

            bool Pulse()
            {
                Verify();
                if (options.Output.IsDiscrete)
                {
                    output.Scroll((WheelDirection)options.Output.Code);
                    Mark(pulse: true, sent: true);
                    return true;
                }
                output.Press(options.Output);
                Mark(sent: true);
                bool complete;
                try
                {
                    var releaseAt = clock.NowUs + options.HoldUs;
                    Wait(Math.Min(releaseAt, limit), clock, safety, token, confinement);
                    complete = releaseAt <= limit;
                }
                finally
                {
                    if (Volatile.Read(ref physicalOwner) == 0)
                    {
                        output.Release(options.Output);
                        Mark(pulse: true, sent: true);
                    }
                }
                return complete;
            }
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception ex)
        {
            error = ex.Message;
            windowsCode = (ex as NativeOperationException)?.WindowsCode;
            terminal = StopReason.Safety;
        }
        finally
        {
            lock (gate)
            {
                var reason = requested != StopReason.None ? requested : terminal;
                snapshot = snapshot with
                {
                    State = error is null ? EngineState.Idle : EngineState.Faulted,
                    Reason = reason,
                    Elapsed = Stopwatch.GetElapsedTime(sessionTimestamp),
                    Error = error,
                    WindowsCode = windowsCode
                };
                cancellation = null;
                session.Dispose();
            }
        }
    }

    private static void Wait(long due, ISessionClock clock, ISessionSafety safety, CancellationToken token,
        ICursorConfinement? confinement = null)
    {
        do
        {
            token.ThrowIfCancellationRequested();
            safety.Verify();
            confinement?.Verify();
            var now = clock.NowUs;
            if (now >= due)
                return;
            clock.WaitUntil(Math.Min(due, now + 250_000), token);
        } while (true);
    }

    private void Mark(EngineState? state = null, long? actions = null, bool pulse = false, double? hz = null, bool sent = false)
    {
        lock (gate)
        {
            snapshot = snapshot with
            {
                State = snapshot.State == EngineState.Stopping ? EngineState.Stopping : state ?? snapshot.State,
                Actions = actions ?? snapshot.Actions,
                Pulses = snapshot.Pulses + (pulse ? 1 : 0),
                EventsSent = snapshot.EventsSent + (sent ? 1 : 0),
                MeasuredHz = hz ?? snapshot.MeasuredHz
            };
        }
    }
}
