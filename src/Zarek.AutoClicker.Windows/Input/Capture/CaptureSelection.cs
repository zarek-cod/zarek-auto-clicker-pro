using Zarek.AutoClicker.Core.Models;

namespace Zarek.AutoClicker.Windows.Input.Capture;

public enum SelectionMode { Control, Shortcut, Point }
public enum SelectionStatus { Pending, Cancelled, Assigned, Unreachable }
public readonly record struct SelectionResult(SelectionStatus Status, bool Swallow = false,
    InputBinding Input = default, ScreenPoint Point = default);

public sealed class CaptureSelection(SelectionMode mode, TimeProvider time, InputBinding? positionShortcut = null,
    Func<ScreenPoint>? readCursor = null, Func<ScreenPoint, bool>? canSelect = null)
{
    private readonly long started = time.GetTimestamp();
    private InputBinding? modifier;
    private bool completed;
    public bool Expired => time.GetElapsedTime(started) >= TimeSpan.FromSeconds(10);

    public SelectionResult Observe(PhysicalEvent value)
    {
        if (value.Injected || completed || Expired)
            return default;
        var key = value.Control;
        if (value.Down && key.Kind == InputKind.Keyboard && key.Code == 0x1B)
            return Finish(new(SelectionStatus.Cancelled, true));

        if (mode == SelectionMode.Point)
        {
            if (!value.Down || value.Repeated) return default;
            if (key == InputBinding.Mouse(MouseButton.Left))
                return SelectPoint(value.Point);
            if (positionShortcut is { } configured && configured.Modifiers == value.Modifiers &&
                configured.SameControl(key) && readCursor is not null)
                return SelectPoint(readCursor());
            return default;
        }

        if (key.IsModifier)
        {
            if (mode != SelectionMode.Control)
                return default;
            if (value.Down)
                modifier = key;
            if (value.Down || modifier != key)
                return default;
        }
        else if (!value.Down || value.Repeated)
            return default;

        var candidate = mode == SelectionMode.Shortcut ? value.Shortcut : key;
        return Finish(new(SelectionStatus.Assigned, value.Down, candidate));
    }

    private SelectionResult SelectPoint(ScreenPoint point) => canSelect?.Invoke(point) == false
        ? new(SelectionStatus.Unreachable, true, Point: point)
        : Finish(new(SelectionStatus.Assigned, true, Point: point));

    private SelectionResult Finish(SelectionResult result)
    {
        completed = true;
        return result;
    }
}
