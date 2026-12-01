namespace Zarek.AutoClicker.Core.Models.MultiAction;

public sealed record ActionPlayback(InputBinding Output, long IntervalUs, long HoldUs, long DelayUs, long LimitUs,
    bool DoubleClick, PositionMode Position, ScreenPoint Point, bool LockCursor, RepeatMode Repeat, int Count);

public sealed record MultiActionDefinition(Guid Id, string Name, bool Enabled = true, InputBinding? Output = null,
    long IntervalUs = 100_000, long HoldUs = 8_000, long DelayUs = 0, long LimitUs = 0,
    bool DoubleClick = false, PositionMode Position = PositionMode.Current, ScreenPoint Point = default,
    bool LockCursor = false, RepeatMode Repeat = RepeatMode.Continuous, int Count = 10,
    InputBinding? Start = null, InputBinding? Stop = null)
{
    public ActionPlayback Playback(InputBinding output) =>
        new(output, IntervalUs, HoldUs, DelayUs, LimitUs, DoubleClick, Position, Point, LockCursor, Repeat, Count);
}

public sealed record MultiActionProfile(IReadOnlyList<MultiActionDefinition> Actions,
    InputBinding? Start = null, InputBinding? Stop = null)
{
    public static MultiActionProfile Empty { get; } = new([]);
}

public enum ActionPhase { Waiting, Running, Stopped, Faulted }

public sealed record ActionMetrics(Guid Id, ActionPhase State, double TargetHz, double MeasuredHz,
    long Completed, long Pulses, long Skipped, long MaxLatenessUs, TimeSpan Elapsed, long? Remaining,
    StopReason Reason = StopReason.None, string? Error = null, string? WaitingFor = null,
    long IntervalUs = 0, long HoldUs = 0, long LimitUs = 0, int? WindowsCode = null, long EventsSent = 0)
{
    public bool Active => State is ActionPhase.Waiting or ActionPhase.Running;
}

public sealed record MultiActionSnapshot(EngineState State, IReadOnlyList<ActionMetrics> Actions, TimeSpan Elapsed,
    StopReason Reason = StopReason.None, string? Error = null)
{
    public static MultiActionSnapshot Empty { get; } = new(EngineState.Idle, [], TimeSpan.Zero);
}
