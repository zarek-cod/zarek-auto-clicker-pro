using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;

namespace Zarek.AutoClicker.Windows.Tests;

[TestClass]
public sealed class EmergencySignalTests
{
    private static readonly InputBinding F10 = InputBinding.Emergency.WithoutModifiers();
    private const Modifiers Chord = Modifiers.Control | Modifiers.Shift;

    [TestMethod]
    public void InjectedF10CannotSuppressALaterUnobservedNotification()
    {
        var signal = new EmergencySignal();
        Assert.AreEqual(StopReason.None, signal.Observe(new(F10, Chord, true, false, Injected: true, Timestamp: 500)));
        Assert.AreEqual(StopReason.Safety, signal.OnRegisteredMessage(501));
    }

    [TestMethod]
    public void InjectedNotificationIsConsumedOnceWithoutTriggeringEmergency()
    {
        var signal = new EmergencySignal();
        Assert.AreEqual(StopReason.None, signal.Observe(new(F10, Chord, true, false, Injected: true, Timestamp: 500)));
        Assert.AreEqual(StopReason.None, signal.OnRegisteredMessage(500));
        Assert.AreEqual(StopReason.Safety, signal.OnRegisteredMessage(500));
    }

    [TestMethod]
    public void PhysicalChordStopsEvenWhenAnInjectedEventPrecededIt()
    {
        var signal = new EmergencySignal();
        signal.Observe(new(F10, Chord, true, false, Injected: true, Timestamp: 520));
        Assert.AreEqual(StopReason.Emergency, signal.Observe(new(F10, Chord, true, false, Timestamp: 520)));
        Assert.AreEqual(StopReason.None, signal.OnRegisteredMessage(520));
    }

    [TestMethod]
    public void F10WithInjectedModifierDoesNotBecomeAPhysicalEmergency()
    {
        var signal = new EmergencySignal();
        var shift = InputBinding.Key(0xA0, 0x2A);
        signal.Observe(new(shift, Modifiers.Control, true, false, Injected: true));
        Assert.AreEqual(StopReason.None, signal.Observe(new(F10, Modifiers.Control, true, false, Timestamp: 24)));
        Assert.AreEqual(StopReason.None, signal.OnRegisteredMessage(24));
        signal.Observe(new(shift, Modifiers.Control, false, false, Injected: true));
        Assert.AreEqual(StopReason.None, signal.Observe(new(F10, Modifiers.Control, true, false, Timestamp: 25)));
        Assert.AreEqual(StopReason.Safety, signal.OnRegisteredMessage(25));
    }
}
