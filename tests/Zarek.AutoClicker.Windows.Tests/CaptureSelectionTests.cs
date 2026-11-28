using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Input.Capture;

namespace Zarek.AutoClicker.Windows.Tests;

[TestClass]
public sealed class CaptureSelectionTests
{
    [TestMethod]
    public void IgnoresOpeningReleaseRepetitionAndInjectedInputs()
    {
        var session = new CaptureSelection(SelectionMode.Control, TimeProvider.System);
        var left = InputBinding.Mouse(MouseButton.Left);
        Assert.AreEqual(SelectionStatus.Pending, session.Observe(new(left, Modifiers.None, false, false)).Status);
        Assert.AreEqual(SelectionStatus.Pending, session.Observe(new(left, Modifiers.None, true, true)).Status);
        Assert.AreEqual(SelectionStatus.Pending, session.Observe(new(left, Modifiers.None, true, false, Injected: true)).Status);
        var right = InputBinding.Mouse(MouseButton.Right);
        Assert.AreEqual(new SelectionResult(SelectionStatus.Assigned, true, right),
            session.Observe(new(right, Modifiers.None, true, false)));
        Assert.AreEqual(SelectionStatus.Pending, session.Observe(new(left, Modifiers.None, true, false)).Status);
    }

    [TestMethod]
    public void AcceptsLeftClickAndNegativePhysicalCoordinates()
    {
        var session = new CaptureSelection(SelectionMode.Point, TimeProvider.System);
        var point = new ScreenPoint(-680, 250);
        Assert.AreEqual(new SelectionResult(SelectionStatus.Assigned, true, Point: point),
            session.Observe(new(InputBinding.Mouse(MouseButton.Left), Modifiers.None, true, false, point)));
    }

    [TestMethod]
    public void CapturesShortcutModifiersAndPhysicalKeyIdentity()
    {
        var session = new CaptureSelection(SelectionMode.Shortcut, TimeProvider.System);
        var control = InputBinding.Key(0xA3, 0x1D, true);
        Assert.AreEqual(SelectionStatus.Pending, session.Observe(new(control, Modifiers.Control, true, false)).Status);
        var enter = InputBinding.Key(0x0D, 0x1C, true);
        Assert.AreEqual(enter with { Modifiers = Modifiers.Control },
            session.Observe(new(enter, Modifiers.Control, true, false)).Input);
    }

    [TestMethod]
    public void EscapeCancelsAndTimeoutIgnoresTheNextInput()
    {
        var time = new TestTime();
        var session = new CaptureSelection(SelectionMode.Control, time);
        Assert.AreEqual(SelectionStatus.Cancelled,
            session.Observe(new(InputBinding.Key(0x1B), Modifiers.None, true, false)).Status);
        session = new(SelectionMode.Control, time);
        time.Seconds = 10;
        Assert.IsTrue(session.Expired);
        Assert.AreEqual(SelectionStatus.Pending,
            session.Observe(new(InputBinding.Key(0x75), Modifiers.None, true, false)).Status);
    }

    private sealed class TestTime : TimeProvider
    {
        public long Seconds { get; set; }
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
    }

    [TestMethod]
    public void WheelCaptureConsumesAnImpulseAndNeverAssumesARelease()
    {
        var session = new CaptureSelection(SelectionMode.Shortcut, TimeProvider.System);
        var binding = InputBinding.Wheel(WheelDirection.Down);
        Assert.AreEqual(SelectionStatus.Pending,
            session.Observe(new(binding, Modifiers.Shift, true, false, Injected: true)).Status);
        var result = session.Observe(new(binding, Modifiers.Shift, true, false));
        Assert.AreEqual(new SelectionResult(SelectionStatus.Assigned, true, binding with { Modifiers = Modifiers.Shift }), result);
        Assert.AreEqual(SelectionStatus.Pending, session.Observe(new(binding, Modifiers.Shift, true, false)).Status);
    }
}
