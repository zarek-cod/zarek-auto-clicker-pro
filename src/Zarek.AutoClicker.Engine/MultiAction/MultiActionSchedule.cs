using System.Collections.Concurrent;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation;

namespace Zarek.AutoClicker.Engine.MultiAction;

internal sealed class MultiActionSchedule(ISessionClock clock, IInputOutput output, ICursorControl cursor,
    ISessionSafety safety, CancellationToken cancellation, ConcurrentDictionary<Guid, byte> physicalOwners,
    ConcurrentDictionary<Guid, byte> acquired, Func<ScreenPoint, bool>? pointerAvailable, Action<Guid> finished)
{
    private enum Step { Release, Expire, Begin, Second }
    private sealed record Entry(ActionRun Action, Step Step, long Due);
    private readonly PriorityQueue<Entry, (long Due, Step Step, long Sequence)> events = new();
    private readonly Dictionary<Guid, ActionRun> actions = [];
    private readonly LinkedList<ActionRun> pointerQueue = new();
    private long sequence;
    private long lastTime;
    private ActionRun? pointerOwner;
    private ICursorConfinement? confinement;

    public bool HasWork => events.Count != 0;
    public long Deadline => events.Peek().Due;

    public void Add(IEnumerable<MultiActionDefinition> definitions, IReadOnlySet<Guid> retain)
    {
        foreach (var item in actions.Values.Where(item => !item.Active && !retain.Contains(item.Id)).ToArray())
            actions.Remove(item.Id);
        var now = ReadTime();
        foreach (var definition in definitions)
        {
            var action = new ActionRun(definition);
            actions[action.Id] = action;
            Enqueue(action, Step.Begin, now + action.Options.DelayUs);
        }
    }

    public void Verify()
    {
        cancellation.ThrowIfCancellationRequested();
        safety.Verify();
        confinement?.Verify();
    }

    public bool ExecuteDue()
    {
        if (!events.TryPeek(out var entry, out _) || entry.Due > ReadTime())
            return false;
        events.Dequeue();
        var action = entry.Action;
        if (entry.Step == Step.Expire) action.Expiry = null;
        else action.Next = null;

        if (physicalOwners.ContainsKey(action.Id))
        {
            PhysicalConflict(action);
            return true;
        }

        switch (entry.Step)
        {
            case Step.Release:
                Release(action);
                if (action.DoubleClick && !action.Second)
                    Enqueue(action, Step.Second, ReadTime() + AutomationRules.DoubleGapUs);
                else
                    Complete(action);
                break;
            case Step.Expire: Finish(action, StopReason.Limit); break;
            default: Begin(action, entry, entry.Step == Step.Second); break;
        }
        return true;
    }

    private void Begin(ActionRun action, Entry entry, bool second)
    {
        var now = ReadTime();
        if (now >= action.EndAt)
        {
            Finish(action, StopReason.Limit);
            return;
        }
        if (action.Options.Output.IsPointer && pointerOwner is { } other && other != action)
        {
            action.Skipped++;
            action.PointerTurn = pointerQueue.AddLast(action);
            Wait(action, "El cursor está ocupado por otra tarjeta. Esta acción seguirá al quedar libre.");
            return;
        }

        try
        {
            if (action.Options.Output.IsPointer)
            {
                var point = action.Options.Position == PositionMode.Fixed ? action.Options.Point : cursor.Position;
                if (pointerAvailable?.Invoke(point) == false)
                {
                    WaitOutsideZarek(action, second);
                    return;
                }
                Position(action);
                if (pointerAvailable is not null && !pointerAvailable(cursor.Position))
                {
                    WaitOutsideZarek(action, second);
                    return;
                }
            }
            Verify();
            if (physicalOwners.ContainsKey(action.Id))
            {
                PhysicalConflict(action);
                return;
            }

            now = ReadTime();
            action.WaitingFor = null;
            action.State = ActionPhase.Running;
            if (action.StartedAt is null)
            {
                action.StartedAt = now;
                if (action.Options.LimitUs != 0)
                {
                    action.EndAt = now + action.Options.LimitUs;
                    Enqueue(action, Step.Expire, action.EndAt);
                }
            }
            if (!second)
            {
                action.NominalBegin = entry.Due;
                action.LastBegin = now;
                action.MaxLatenessUs = Math.Max(action.MaxLatenessUs, now - entry.Due);
            }

            var input = action.Options.Output;
            if (input.IsDiscrete)
            {
                output.Scroll((WheelDirection)input.Code);
                action.Pulses++;
                action.EventsSent++;
                Complete(action);
            }
            else
            {
                acquired.TryAdd(action.Id, 0);
                if (physicalOwners.ContainsKey(action.Id))
                {
                    PhysicalConflict(action);
                    return;
                }
                output.Press(input);
                action.Held = true;
                action.Second = second;
                action.Pulses++;
                action.EventsSent++;
                Enqueue(action, Step.Release, ReadTime() + action.Options.HoldUs);
            }
        }
        catch (InvalidOperationException exception) when (!action.Held && safety.Available)
        {
            var reason = exception is InputAlreadyPressedException ? StopReason.PhysicalConflict : StopReason.Safety;
            Finish(action, reason, exception.Message, (exception as NativeOperationException)?.WindowsCode);
        }
    }

    private static void Wait(ActionRun action, string message)
    {
        action.State = ActionPhase.Waiting;
        action.WaitingFor = message;
    }

    private void WaitOutsideZarek(ActionRun action, bool second)
    {
        const string message = "Mueve el cursor fuera de ZAREK o deja visible la posición fija para enviar los clics o la rueda.";
        if (confinement is not null)
        {
            Finish(action, StopReason.Safety, message);
            return;
        }
        ReturnPointer(action);
        Wait(action, message);
        if (second) action.Skipped++;
        var retry = ReadTime() + 25_000;
        Enqueue(action, Step.Begin, second ? Math.Max(retry, action.LastBegin + action.Options.IntervalUs) : retry);
    }

    private void ReturnPointer(ActionRun action)
    {
        if (action.PointerTurn is { } waiting)
        {
            pointerQueue.Remove(waiting);
            action.PointerTurn = null;
        }
        if (pointerOwner != action)
            return;
        pointerOwner = null;
        if (pointerQueue.First is not { } next)
            return;
        pointerQueue.RemoveFirst();
        pointerOwner = next.Value;
        pointerOwner.PointerTurn = null;
        Enqueue(pointerOwner, Step.Begin, lastTime);
    }

    private void Position(ActionRun action)
    {
        var options = action.Options;
        pointerOwner = action;
        if (options.LockCursor && !action.Locked)
        {
            confinement ??= cursor.Confine(options.Point, Verify);
            action.Locked = true;
        }
        if (confinement is not null)
            return;
        if (options.Position == PositionMode.Fixed)
            cursor.Move(options.Point);
    }

    private void Complete(ActionRun action)
    {
        ReturnPointer(action);
        action.Completed++;
        action.FirstBegin ??= action.LastBegin;
        action.MeasuredHz = action.Completed > 1 && action.LastBegin > action.FirstBegin.Value
            ? (action.Completed - 1) * 1_000_000d / (action.LastBegin - action.FirstBegin.Value) : 0;
        if (action.Options.Repeat == RepeatMode.Count && action.Completed >= action.Options.Count)
        {
            Finish(action, StopReason.Completed);
            return;
        }
        var now = ReadTime();
        var interval = action.Options.IntervalUs;
        var next = action.NominalBegin + interval;
        if (next < action.LastBegin + interval * 3 / 4 || next < now)
        {
            action.Skipped += Math.Max(0, (now - next) / interval + (now > next ? 1 : 0));
            next = Math.Max(action.LastBegin + interval, now);
        }
        Enqueue(action, Step.Begin, next);
    }

    private void Release(ActionRun action)
    {
        if (!action.Held)
        {
            acquired.TryRemove(action.Id, out _);
            return;
        }
        if (!physicalOwners.ContainsKey(action.Id))
        {
            output.Release(action.Options.Output);
            action.EventsSent++;
        }
        action.Held = false;
        acquired.TryRemove(action.Id, out _);
    }

    public void Stop(Guid id, StopReason reason)
    {
        if (actions.TryGetValue(id, out var action) && action.Active)
        {
            if (reason == StopReason.PhysicalConflict) PhysicalConflict(action);
            else Finish(action, reason);
        }
    }

    private void PhysicalConflict(ActionRun action) =>
        Finish(action, StopReason.PhysicalConflict, "Se detectó el uso físico de esta entrada. Suéltala antes de reiniciar la tarjeta.");

    private void Finish(ActionRun action, StopReason reason, string? error = null, int? windowsCode = null)
    {
        Release(action);
        if (action.Next is { } next) events.Remove(next, out _, out _);
        if (action.Expiry is { } expiry) events.Remove(expiry, out _, out _);
        action.Next = action.Expiry = null;
        ReturnPointer(action);
        if (action.Locked)
        {
            action.Locked = false;
            if (!actions.Values.Any(item => item.Locked))
            {
                var lease = confinement;
                confinement = null;
                lease?.Dispose();
            }
        }
        action.State = error is null ? ActionPhase.Stopped : ActionPhase.Faulted;
        action.Reason = reason;
        action.Error = error;
        action.WindowsCode = windowsCode;
        action.WaitingFor = null;
        action.FinishedAt = lastTime;
        finished(action.Id);
    }

    private void Enqueue(ActionRun action, Step step, long due)
    {
        var entry = new Entry(action, step, due);
        if (step == Step.Expire) action.Expiry = entry;
        else action.Next = entry;
        events.Enqueue(entry, (due, step, sequence++));
    }

    private long ReadTime() => lastTime = clock.NowUs;

    public MultiActionSnapshot Snapshot()
    {
        var now = lastTime;
        var items = actions.Values.Select(action => action.Metrics(now)).ToArray();
        var state = items.Any(item => item.State == ActionPhase.Running) ? EngineState.Running :
            items.Any(item => item.Active) ? EngineState.Armed : EngineState.Idle;
        return new(state, items, TimeSpan.FromMicroseconds(now));
    }

    public string? Close(StopReason reason)
    {
        string? error = null;
        foreach (var action in actions.Values)
        {
            if (!action.Active) continue;
            try { Finish(action, reason); }
            catch (Exception exception)
            {
                error ??= exception.Message;
                action.State = ActionPhase.Faulted;
                action.Reason = StopReason.Safety;
                action.Error = exception.Message;
                action.WindowsCode = (exception as NativeOperationException)?.WindowsCode;
                action.FinishedAt = lastTime;
            }
        }
        try { confinement?.Dispose(); }
        catch (Exception exception) { error ??= exception.Message; }
        events.Clear();
        return error;
    }

    private sealed class ActionRun(MultiActionDefinition definition)
    {
        public Guid Id { get; } = definition.Id;
        public ActionPlayback Options { get; } = definition.Playback(definition.Output!.Value);
        public ActionPhase State { get; set; } = ActionPhase.Waiting;
        public bool Active => State is ActionPhase.Waiting or ActionPhase.Running;
        public bool DoubleClick => Options.Output.Kind == InputKind.Mouse && Options.DoubleClick;
        public Entry? Next, Expiry;
        public LinkedListNode<ActionRun>? PointerTurn;
        public bool Held, Second, Locked;
        public long? StartedAt, FirstBegin, FinishedAt;
        public long EndAt = long.MaxValue;
        public long NominalBegin, LastBegin, Pulses, Completed, Skipped, MaxLatenessUs;
        public long EventsSent;
        public double MeasuredHz;
        public StopReason Reason;
        public string? Error;
        public string? WaitingFor;
        public int? WindowsCode;

        public ActionMetrics Metrics(long now) => new(Id, State, 1_000_000d / Options.IntervalUs, MeasuredHz,
            Completed, Pulses, Skipped, MaxLatenessUs,
            StartedAt is { } start ? TimeSpan.FromMicroseconds(Math.Max(0, (FinishedAt ?? now) - start)) : TimeSpan.Zero,
            Options.Repeat == RepeatMode.Count ? Math.Max(0, Options.Count - Completed) : null, Reason, Error, WaitingFor,
            Options.IntervalUs, Options.Output.IsDiscrete ? 0 : Options.HoldUs, Options.LimitUs, WindowsCode, EventsSent);
    }
}
