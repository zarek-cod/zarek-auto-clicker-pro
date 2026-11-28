using System.Diagnostics;
using Zarek.AutoClicker.Core.Models;

namespace Zarek.AutoClicker.Windows.Input.Capture;

public enum SelectionMode { Control, Shortcut, Point }
public enum SelectionStatus { Pending, Cancelled, Assigned }
public readonly record struct SelectionResult(SelectionStatus Status, bool Swallow = false,
    InputBinding Input = default, ScreenPoint Point = default);

public sealed class CaptureSelection(SelectionMode mode, TimeProvider time)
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
            return value.Down && !value.Repeated && key == InputBinding.Mouse(MouseButton.Left)
                ? Finish(new(SelectionStatus.Assigned, true, Point: value.Point)) : default;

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

    private SelectionResult Finish(SelectionResult result)
    {
        completed = true;
        return result;
    }
}
