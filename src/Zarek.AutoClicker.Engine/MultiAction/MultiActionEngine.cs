using System.Collections.Concurrent;
using System.Diagnostics;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation.MultiAction;

namespace Zarek.AutoClicker.Engine.MultiAction;

public sealed class MultiActionEngine(Func<ISessionClock> clock, IInputOutput output, ICursorControl cursor,
    Func<ScreenPoint, bool>? pointerAvailable = null)
{
    private readonly object gate = new();
    private Run? current;
    private MultiActionSnapshot snapshot = MultiActionSnapshot.Empty;
    private Task worker = Task.CompletedTask;

    public MultiActionSnapshot Snapshot => Volatile.Read(ref snapshot);
    public bool Busy { get { lock (gate) return current is not null; } }

    public bool IsActive(Guid id)
    {
        lock (gate)
            return current?.Reserved.ContainsKey(id) == true;
    }

    public bool Tracks(InputBinding control)
    {
        lock (gate)
            return current?.Reserved.Values.Any(action => action.Output!.Value.SameControl(control)) == true;
    }

    public string? Start(MultiActionProfile profile, IReadOnlyCollection<Guid> requested, ISessionSafety safety,
        long doubleClickWindowUs, AutomationOptions? single = null)
    {
        var frozen = profile with { Actions = profile.Actions?.ToArray()! };
        var error = MultiActionRules.Validate(frozen, single, doubleClickWindowUs);
        if (error is not null)
            return error;
        var selection = frozen.Actions.Where(action => requested.Contains(action.Id)).ToArray();
        if (selection.Length == 0 || selection.Length != requested.Distinct().Count())
            return "Selecciona acciones válidas para iniciar.";
        lock (gate)
        {
            if (!safety.Available)
                return "La parada de emergencia no está disponible.";
            var run = current;
            if (run is { Accepting: false } || run?.Cancellation.IsCancellationRequested == true)
                return "Espera a que termine la parada.";
            var active = run?.Reserved.Values.ToArray() ?? [];
            var addition = selection.Where(action => active.All(item => item.Id != action.Id)).ToArray();
            if (addition.Length == 0)
                return null;
            var combined = active.Concat(addition).ToArray();
            // Cotejar las opciones efectivamente congeladas aunque el llamador presente otro perfil.
            error = MultiActionRules.Validate(frozen with
            {
                Actions = frozen.Actions.Where(action => active.All(item => item.Id != action.Id)).Concat(active).ToArray()
            }, single, doubleClickWindowUs) ?? MultiActionRules.ValidateRun(combined);
            if (error is not null)
                return error;
            foreach (var action in addition)
                if (action.Output!.Value.IsPointer && action.Position == PositionMode.Fixed && !cursor.Contains(action.Point))
                    return $"{action.Name} tiene una posición fuera de los monitores activos.";

            run ??= new Run(safety);
            foreach (var action in addition)
                run.Reserved.Add(action.Id, action);
            run.Commands.Enqueue(new AddActions(addition, frozen.Actions.Select(action => action.Id).ToHashSet()));
            if (current is null)
            {
                current = run;
                Volatile.Write(ref snapshot, new(EngineState.Armed, [], TimeSpan.Zero));
                worker = Task.Factory.StartNew(() => Execute(run), CancellationToken.None,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            else
                run.Wake.Set();
            return null;
        }
    }

    public void StopAction(Guid id)
    {
        lock (gate)
        {
            if (current is { Accepting: true } run && run.Reserved.ContainsKey(id) && run.PendingStops.Add(id))
            {
                run.Commands.Enqueue(new RemoveAction(id, StopReason.Requested));
                run.Wake.Set();
            }
        }
    }

    public bool PhysicalDown(InputBinding input, bool fromControls = false)
    {
        lock (gate)
        {
            if (current is not { } run)
                return false;
            foreach (var action in run.Reserved.Values)
            {
                if (!action.Output!.Value.SameControl(input))
                    continue;
                if (fromControls && !run.Acquired.ContainsKey(action.Id))
                    return false;
                // La bajada física seguirá su ruta normal. Su subida pasa a controlar la entrada.
                if (run.PhysicalOwners.TryAdd(action.Id, 0) && run.Accepting)
                {
                    run.Commands.Enqueue(new RemoveAction(action.Id, StopReason.PhysicalConflict));
                    run.Wake.Set();
                }
                return true;
            }
            return false;
        }
    }

    public Task Stop(StopReason reason = StopReason.Requested)
    {
        lock (gate)
        {
            if (current is { } run)
            {
                if (run.Reason == StopReason.None || reason == StopReason.Emergency ||
                    reason == StopReason.Safety && run.Reason != StopReason.Emergency)
                    run.Reason = reason;
                run.Accepting = false;
                run.Cancellation.Cancel();
                Volatile.Write(ref snapshot, Snapshot with { State = EngineState.Stopping });
            }
            return worker;
        }
    }

    private void Execute(Run run)
    {
        MultiActionSchedule? schedule = null;
        ISessionClock? timer = null;
        string? error = null;
        try
        {
            timer = clock();
            schedule = new(timer, output, cursor, run.Safety, run.Cancellation.Token, run.PhysicalOwners, run.Acquired, pointerAvailable,
                id =>
                {
                    lock (gate)
                    {
                        run.PhysicalOwners.TryRemove(id, out _);
                        run.Reserved.Remove(id);
                        run.PendingStops.Remove(id);
                    }
                });
            long nextPublish = 0;
            while (true)
            {
                run.Cancellation.Token.ThrowIfCancellationRequested();
                run.Safety.Verify();
                while (run.Commands.TryDequeue(out var command))
                {
                    run.Cancellation.Token.ThrowIfCancellationRequested();
                    switch (command)
                    {
                        case AddActions add: schedule.Add(add.Actions, add.Retain); break;
                        case RemoveAction remove: schedule.Stop(remove.Id, remove.Reason); break;
                    }
                }
                var now = timer.NowUs;
                if (now >= nextPublish)
                {
                    Publish(schedule, run);
                    nextPublish = now + 100_000;
                }
                if (!schedule.HasWork)
                {
                    lock (gate)
                    {
                        if (!run.Commands.IsEmpty)
                            continue;
                        run.Accepting = false;
                    }
                    break;
                }

                schedule.Verify();
                if (!schedule.ExecuteDue())
                    timer.WaitUntil(Math.Min(schedule.Deadline, nextPublish), run.Cancellation.Token, run.Wake);
            }
        }
        catch (OperationCanceledException) when (run.Cancellation.IsCancellationRequested) { }
        catch (Exception exception) { error = exception.Message; }
        finally
        {
            StopReason reason;
            lock (gate)
            {
                run.Accepting = false;
                reason = run.Reason != StopReason.None ? run.Reason : error is null ? StopReason.Completed : StopReason.Safety;
            }
            var final = Snapshot;
            try
            {
                var cleanupError = schedule?.Close(reason);
                error ??= cleanupError;
                final = schedule?.Snapshot() ?? MultiActionSnapshot.Empty;
            }
            catch (Exception cleanup) { error ??= cleanup.Message; }
            try { timer?.Dispose(); }
            catch (Exception cleanup) { error ??= cleanup.Message; }
            lock (gate)
            {
                if (run.Reason != StopReason.None) reason = run.Reason;
                Volatile.Write(ref snapshot, final with
                {
                    State = error is null ? EngineState.Idle : EngineState.Faulted,
                    Elapsed = Stopwatch.GetElapsedTime(run.Started),
                    Reason = reason,
                    Error = error
                });
                current = null;
                run.Wake.Dispose();
                run.Cancellation.Dispose();
            }
        }
    }

    private void Publish(MultiActionSchedule schedule, Run run)
    {
        var next = schedule.Snapshot() with { Elapsed = Stopwatch.GetElapsedTime(run.Started) };
        lock (gate)
            if (!run.Cancellation.IsCancellationRequested)
                Volatile.Write(ref snapshot, next);
    }

    private abstract record Command;
    private sealed record AddActions(MultiActionDefinition[] Actions, HashSet<Guid> Retain) : Command;
    private sealed record RemoveAction(Guid Id, StopReason Reason) : Command;

    private sealed class Run(ISessionSafety safety)
    {
        public long Started { get; } = Stopwatch.GetTimestamp();
        public ISessionSafety Safety { get; } = safety;
        public CancellationTokenSource Cancellation { get; } = new();
        public AutoResetEvent Wake { get; } = new(false);
        public ConcurrentQueue<Command> Commands { get; } = new();
        public ConcurrentDictionary<Guid, byte> PhysicalOwners { get; } = new();
        public ConcurrentDictionary<Guid, byte> Acquired { get; } = new();
        public Dictionary<Guid, MultiActionDefinition> Reserved { get; } = [];
        public HashSet<Guid> PendingStops { get; } = [];
        public bool Accepting { get; set; } = true;
        public StopReason Reason { get; set; }
    }
}
