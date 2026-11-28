using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Engine.Autoclicker;
using Zarek.AutoClicker.Engine.Safety;

namespace Zarek.AutoClicker.Engine.Tests;

[TestClass]
public sealed class AutomationEngineTests
{
    private static readonly AutomationOptions Options = new(
        InputBinding.Mouse(MouseButton.Left), InputBinding.Key(0x75), InputBinding.Key(0x76),
        50_000, 2_000, 0, 0, Repeat: RepeatMode.Count, Count: 3);

    [TestMethod]
    public async Task SendsExactDoubleClickCountAtTheSelectedPoint()
    {
        var (engine, cursor, output, safety) = Create(() => new TestClock());
        var point = new ScreenPoint(-5, 15);
        Assert.IsTrue(engine.Start(Options with { DoubleClick = true, Position = PositionMode.Fixed, Point = point }, safety, 500_000));
        await WaitForEnd(engine);
        Assert.AreEqual(3L, engine.Snapshot.Actions);
        Assert.AreEqual(6L, engine.Snapshot.Pulses);
        Assert.AreEqual(20d, engine.Snapshot.MeasuredHz);
        Assert.AreEqual(point, cursor.Position);
        Assert.AreEqual(6, output.Releases);
    }

    [TestMethod]
    public async Task CancelsAndReleasesAKeyAndCursorThatAreStillHeld()
    {
        var (engine, cursor, output, safety) = Create(() => new BlockingClock());
        Assert.IsTrue(engine.Start(Options with { Position = PositionMode.Fixed, LockCursor = true }, safety, 500_000));
        await output.FirstPress.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsTrue(cursor.Confined);
        Assert.IsFalse(engine.Start(Options, safety, 500_000));
        await engine.Stop(StopReason.Emergency).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsFalse(cursor.Confined);
        Assert.AreEqual(1, output.Releases);
        Assert.AreEqual(0L, engine.Snapshot.Actions);
        Assert.AreEqual(StopReason.Emergency, engine.Snapshot.Reason);
    }

    [TestMethod]
    public async Task AppliesDelayAndStopsAtTimeLimitDuringDoubleClick()
    {
        var clock = new TestClock();
        var (engine, _, output, safety) = Create(() => clock);
        Assert.IsTrue(engine.Start(Options with { DoubleClick = true, DelayUs = 350_000, LimitUs = 15_000 }, safety, 500_000));
        await WaitForEnd(engine);
        Assert.AreEqual(365_000L, clock.NowUs);
        Assert.AreEqual(0L, engine.Snapshot.Actions);
        Assert.AreEqual(1, output.Releases);
        Assert.AreEqual(StopReason.Limit, engine.Snapshot.Reason);
    }

    [TestMethod]
    public void RejectsStartWithoutSafety()
    {
        var (engine, cursor, _, safety) = Create(() => new TestClock());
        safety.Invalidate();
        Assert.IsFalse(engine.Start(Options, safety, 500_000));
        Assert.IsFalse(cursor.Confined);
        Assert.AreEqual(EngineState.Faulted, engine.Snapshot.State);
    }

    [TestMethod]
    public async Task StartsTimeLimitAfterAcquiringCursorConfinement()
    {
        var clock = new TestClock();
        var (engine, cursor, output, safety) = Create(() => clock);
        cursor.Setup = () => clock.WaitUntil(275_000, CancellationToken.None);
        Assert.IsTrue(engine.Start(Options with { Position = PositionMode.Fixed, LockCursor = true, LimitUs = 10_000 },
            safety, 500_000));
        await WaitForEnd(engine);
        Assert.AreEqual(1, output.Releases);
        Assert.AreEqual(285_000L, clock.NowUs);
        Assert.IsFalse(cursor.Confined);
    }

    private static (AutomationEngine, TestCursor, TestOutput, SessionSafety) Create(Func<ISessionClock> factory)
    {
        var cursor = new TestCursor();
        var output = new TestOutput();
        var safety = new SessionSafety();
        safety.Enable();
        return (new(factory, output, cursor), cursor, output, safety);
    }

    [TestMethod]
    public async Task SendsWheelStepsWithoutPressOrRelease()
    {
        var (engine, cursor, output, safety) = Create(() => new TestClock());
        Assert.IsTrue(engine.Start(Options with { Output = InputBinding.Wheel(WheelDirection.Up), HoldUs = 0,
            Position = PositionMode.Fixed, Point = new(-50, 12) }, safety, 500_000));
        await WaitForEnd(engine);
        Assert.AreEqual(3, output.Scrolls);
        Assert.AreEqual(3L, engine.Snapshot.Pulses);
        Assert.AreEqual(0, output.Releases);
        Assert.IsFalse(output.FirstPress.Task.IsCompleted);
        Assert.AreEqual(new ScreenPoint(-50, 12), cursor.Position);
    }

    [TestMethod]
    public void SessionSafetyRequiresBothHeartbeatAndAnIndependentEmergencyMonitor()
    {
        var registered = true;
        var safety = new SessionSafety(() => registered);
        safety.Enable();
        Assert.IsTrue(safety.Available);
        registered = false;
        safety.Beat();
        Assert.IsFalse(safety.Available);
        safety.Invalidate();
        registered = true;
        Assert.IsFalse(safety.Available);
    }

    private static async Task WaitForEnd(AutomationEngine engine)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (engine.Snapshot.State is EngineState.Armed or EngineState.Running or EngineState.Stopping)
            await Task.Delay(1, timeout.Token);
    }

    private sealed class TestClock : ISessionClock
    {
        public long NowUs { get; private set; }
        public void WaitUntil(long deadlineUs, CancellationToken cancellationToken) => NowUs = deadlineUs;
        public void Dispose() { }
    }

    private sealed class BlockingClock : ISessionClock
    {
        public long NowUs => 0;
        public void WaitUntil(long deadlineUs, CancellationToken cancellationToken)
        {
            cancellationToken.WaitHandle.WaitOne();
            cancellationToken.ThrowIfCancellationRequested();
        }
        public void Dispose() { }
    }

    private sealed class TestCursor : ICursorControl, ICursorConfinement
    {
        public ScreenPoint Position { get; private set; }
        public bool Confined { get; private set; }
        public Action? Setup { get; set; }
        public bool Contains(ScreenPoint point) => true;
        public void Move(ScreenPoint point) => Position = point;
        public ICursorConfinement Confine(ScreenPoint point, Action verifySafety)
        {
            Setup?.Invoke();
            verifySafety();
            Move(point);
            Confined = true;
            return this;
        }
        public void Dispose() => Confined = false;
        public void Verify() { }
    }

    private sealed class TestOutput : IInputOutput
    {
        public TaskCompletionSource FirstPress { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Releases { get; private set; }
        public int Scrolls { get; private set; }
        public void Press(InputBinding input) => FirstPress.TrySetResult();
        public void Release(InputBinding input) => Releases++;
        public void Scroll(WheelDirection direction) => Scrolls++;
    }
}
