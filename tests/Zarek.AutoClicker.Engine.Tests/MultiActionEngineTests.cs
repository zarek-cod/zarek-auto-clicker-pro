using System.Collections.Concurrent;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Engine.MultiAction;

namespace Zarek.AutoClicker.Engine.Tests;

[TestClass]
public sealed class MultiActionEngineTests
{
    private sealed record Entry(long Time, string Event, InputBinding Input, ScreenPoint Point = default);
    private static MultiActionDefinition Key(int key, int count = 2, long hold = 12_000, long interval = 20_000) =>
        new(Guid.NewGuid(), ((char)key).ToString(), Output: InputBinding.Key(key), IntervalUs: interval,
            HoldUs: hold, Repeat: RepeatMode.Count, Count: count);

    [TestMethod]
    public async Task OrdersEqualDeadlinesAndOverlapsIndependentHolds()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var a = Key('A');
        var b = Key('B', count: 3, hold: 4_000, interval: 14_000);
        Assert.IsNull(engine.Start(new([a, b]), [a.Id, b.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        CollectionAssert.AreEqual(new long[] { 0, 0, 4_000, 12_000, 14_000, 18_000, 20_000, 28_000, 32_000, 32_000 },
            device.Entries.Select(x => x.Time).ToArray());
        CollectionAssert.AreEqual(new[] { "A+", "B+", "B-", "A-", "B+", "B-", "A+", "B+", "A-", "B-" },
            device.Entries.Select(x => ((char)x.Input.Code) + x.Event).ToArray());
        Assert.AreEqual(5L, engine.Snapshot.Actions.Sum(x => x.Completed));
    }

    [TestMethod]
    public async Task DelayAndLimitAreIndependentAndLimitReleasesAnIncompletePulse()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var a = Key('A');
        var b = Key('B') with { DelayUs = 5_000, LimitUs = 4_000 };
        Assert.IsNull(engine.Start(new([a, b]), [a.Id, b.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        var metrics = engine.Snapshot.Actions.Single(m => m.Id == b.Id);
        Assert.AreEqual(StopReason.Limit, metrics.Reason);
        Assert.AreEqual(0L, metrics.Completed);
        Assert.AreEqual(1L, metrics.Pulses);
        CollectionAssert.AreEqual(new long[] { 5_000, 9_000 }, device.Entries.Where(x => x.Input == b.Output).Select(x => x.Time).ToArray());
        Assert.AreEqual(2L, engine.Snapshot.Actions.Single(m => m.Id == a.Id).Completed);
    }

    [TestMethod]
    public async Task StopsOneThenTransfersThePhysicalInputAndReleasesOtherKeysInEmergency()
    {
        var clock = new TestClock(paused: true);
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var a = Key('A');
        var b = Key('B');
        var c = Key('C');
        Assert.IsNull(engine.Start(new([a, b, c]), [a.Id, b.Id, c.Id], new Safety(), 500_000));
        try
        {
            await WaitFor(() => device.Entries.Count == 3);
            engine.StopAction(a.Id);
            await WaitFor(() => !engine.IsActive(a.Id));
            Assert.IsTrue(engine.IsActive(b.Id));
            Assert.IsTrue(engine.PhysicalDown(b.Output!.Value));
            await WaitFor(() => !engine.IsActive(b.Id));
            Assert.IsTrue(engine.IsActive(c.Id));
        }
        finally { await engine.Stop(StopReason.Emergency).WaitAsync(TimeSpan.FromSeconds(3)); }
        Assert.AreEqual(StopReason.Emergency, engine.Snapshot.Reason);
        Assert.AreEqual(StopReason.PhysicalConflict, engine.Snapshot.Actions.Single(m => m.Id == b.Id).Reason);
        CollectionAssert.AreEqual(new[] { a.Output!.Value, c.Output!.Value }, device.Entries.Where(x => x.Event == "-").Select(x => x.Input).ToArray());
    }

    [TestMethod]
    public async Task SerializesFixedPointerPositionsAndKeepsTheDoubleClickTogether()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var a = Key('A', 1, 7_000, 55_000) with { Output = InputBinding.Mouse(MouseButton.Left),
            Point = new(-30, 300), Position = PositionMode.Fixed, DoubleClick = true };
        var b = a with { Id = Guid.NewGuid(), Name = "B", Output = InputBinding.Mouse(MouseButton.Right), Point = new(250, 300), DoubleClick = false };
        Assert.IsNull(engine.Start(new([a, b]), [a.Id, b.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        var items = device.Entries.ToArray();
        CollectionAssert.AreEqual(new[] { a.Point, a.Point, b.Point }, items.Where(e => e.Event == "+").Select(e => e.Point).ToArray());
        CollectionAssert.AreEqual(new[] { a.Output!.Value, a.Output.Value, a.Output.Value, a.Output.Value,
            b.Output!.Value, b.Output.Value }, items.Select(e => e.Input).ToArray());
        Assert.IsGreaterThan(0L, engine.Snapshot.Actions.Single(m => m.Id == b.Id).Skipped);
    }

    [TestMethod]
    public async Task InputFailureStopsOnlyItsActionAndTimerFailureStopsSafely()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock) { FailPress = 'A' };
        var a = Key('A');
        var b = Key('B');
        var engine = new MultiActionEngine(() => clock, device, device);
        Assert.IsNull(engine.Start(new([a, b]), [a.Id, b.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        Assert.AreEqual(ActionPhase.Faulted, engine.Snapshot.Actions.Single(m => m.Id == a.Id).State);
        Assert.AreEqual(2L, engine.Snapshot.Actions.Single(m => m.Id == b.Id).Completed);
        engine = new(() => throw new InvalidOperationException("Fallo de prueba"), device, device);
        Assert.IsNull(engine.Start(new([b]), [b.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        Assert.AreEqual(EngineState.Faulted, engine.Snapshot.State);
        Assert.AreEqual(StopReason.Safety, engine.Snapshot.Reason);
    }

    [TestMethod]
    public async Task ContinuesCleanupAfterAReleaseFails()
    {
        var clock = new TestClock(paused: true);
        var device = new TestDevice(clock) { FailRelease = 'A' };
        var a = Key('A');
        var b = Key('B');
        var engine = new MultiActionEngine(() => clock, device, device);
        Assert.IsNull(engine.Start(new([a, b]), [a.Id, b.Id], new Safety(), 500_000));
        try { await WaitFor(() => device.Entries.Count == 2); }
        finally { await engine.Stop(StopReason.Emergency).WaitAsync(TimeSpan.FromSeconds(3)); }
        Assert.AreEqual(EngineState.Faulted, engine.Snapshot.State);
        Assert.AreEqual(ActionPhase.Faulted, engine.Snapshot.Actions.Single(m => m.Id == a.Id).State);
        Assert.IsTrue(device.Entries.Any(x => x.Input == b.Output && x.Event == "-"));
    }

    [TestMethod]
    public async Task WaitFailureAfterPressRestoresPointerConfinementAndReleases()
    {
        var clock = new TestClock(failWait: true);
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var a = Key('A') with { Output = InputBinding.Mouse(MouseButton.Left), LockCursor = true,
            Point = new(-190, 110), Position = PositionMode.Fixed };
        Assert.IsNull(engine.Start(new([a]), [a.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        CollectionAssert.AreEqual(new[] { "+", "-" }, device.Entries.Select(x => x.Event).ToArray());
        Assert.IsFalse(device.Confined);
        Assert.AreEqual(StopReason.Safety, engine.Snapshot.Reason);
        Assert.AreEqual(EngineState.Faulted, engine.Snapshot.State);
    }

    [TestMethod]
    public async Task WaitsWithoutSendingWhileThePointerIsOverTheConfigurationWindow()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device, _ => clock.NowUs >= 50_000);
        var mouse = Key('A', 2, 8_000, 8_000) with { Output = InputBinding.Mouse(MouseButton.Left) };
        Assert.IsNull(engine.Start(new([mouse]), [mouse.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        CollectionAssert.AreEqual(new long[] { 50_000, 58_000, 58_000, 66_000 }, device.Entries.Select(x => x.Time).ToArray());
        Assert.AreEqual(2L, engine.Snapshot.Actions.Single().Completed);
    }

    [TestMethod]
    public async Task GivesQueuedPointerActionsATurnBeforeRepeatingThePreviousButton()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var fast = Key('A', 5, 5_000, 5_000) with { Output = InputBinding.Mouse(MouseButton.Left) };
        var waiting = Key('B', 2, 1_000, 10_000) with { Output = InputBinding.Mouse(MouseButton.Right) };
        Assert.IsNull(engine.Start(new([fast, waiting]), [fast.Id, waiting.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        var starts = device.Entries.Where(x => x.Event == "+").ToArray();
        Assert.AreEqual(fast.Output, starts[0].Input);
        Assert.AreEqual(waiting.Output, starts[1].Input);
        Assert.AreEqual(5_000L, starts[1].Time);
        Assert.HasCount(7, starts);
    }

    [TestMethod]
    public async Task AnAlreadyPressedControlIsReportedWithoutSyntheticRelease()
    {
        var clock = new TestClock();
        var left = InputBinding.Mouse(MouseButton.Left);
        var device = new TestDevice(clock) { AlreadyPressed = left };
        var engine = new MultiActionEngine(() => clock, device, device);
        var mouse = Key('A') with { Output = left };
        var other = Key('B', 1);
        Assert.IsNull(engine.Start(new([mouse, other]), [mouse.Id, other.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        var result = engine.Snapshot.Actions.Single(x => x.Id == mouse.Id);
        Assert.AreEqual(StopReason.PhysicalConflict, result.Reason);
        StringAssert.Contains(result.Error!, "Suelta");
        Assert.IsFalse(device.Entries.Any(x => x.Input == left));
        Assert.AreEqual(1L, engine.Snapshot.Actions.Single(x => x.Id == other.Id).Completed);
    }

    [TestMethod]
    public async Task DistinguishesOneMicrosecondFromAnUnlimitedClick()
    {
        var clock = new TestClock();
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device);
        var click = Key('A', 5, 8_000, 9_001) with { Output = InputBinding.Mouse(MouseButton.Left), LimitUs = 1, Repeat = RepeatMode.Continuous };
        Assert.IsNull(engine.Start(new([click]), [click.Id], new Safety(), 500_000));
        await WaitFor(() => !engine.Busy);
        var limited = engine.Snapshot.Actions.Single();
        Assert.AreEqual(StopReason.Limit, limited.Reason);
        Assert.AreEqual(1L, limited.LimitUs);
        Assert.AreEqual(1L, limited.Pulses);
        Assert.AreEqual(2L, limited.EventsSent);
        Assert.AreEqual(0L, limited.Completed);
        CollectionAssert.AreEqual(new[] { "+", "-" }, device.Entries.Select(item => item.Event).ToArray());

        var unlimited = click with { LimitUs = 0 };
        Assert.IsNull(engine.Start(new([unlimited]), [unlimited.Id], new Safety(), 500_000));
        try { await WaitFor(() => device.Entries.Count >= 12); }
        finally { await engine.Stop(); }
        var stopped = engine.Snapshot.Actions.Single();
        Assert.AreEqual(StopReason.Requested, stopped.Reason);
        Assert.AreEqual(0L, stopped.LimitUs);
        Assert.IsGreaterThan(0L, stopped.Completed);
        Assert.AreEqual(device.Entries.Count(item => item.Event == "+"), device.Entries.Count(item => item.Event == "-"));
    }

    [TestMethod]
    public async Task AControlClickOverTheShellDoesNotTerminateAnUnacquiredMouseAction()
    {
        var clock = new TestClock(paused: true);
        var device = new TestDevice(clock);
        var engine = new MultiActionEngine(() => clock, device, device, _ => false);
        var binding = InputBinding.Mouse(MouseButton.Left);
        var click = Key('A') with { Output = binding };
        Assert.IsNull(engine.Start(new([click]), [click.Id], new Safety(), 500_000));
        try
        {
            await WaitFor(() => engine.Snapshot.Actions.Count == 1);
            Assert.IsFalse(engine.PhysicalDown(binding, fromControls: true));
            Assert.IsTrue(engine.IsActive(click.Id));
            Assert.IsEmpty(device.Entries);
        }
        finally { await engine.Stop(); }
        Assert.AreEqual(StopReason.Requested, engine.Snapshot.Actions.Single().Reason);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!condition())
            await Task.Delay(4, timeout.Token);
    }

    private sealed class TestClock(bool paused = false, bool failWait = false) : ISessionClock
    {
        public long NowUs { get; private set; }
        public void WaitUntil(long deadlineUs, CancellationToken token) => throw new NotSupportedException();
        public void WaitUntil(long deadlineUs, CancellationToken token, WaitHandle wake)
        {
            if (failWait) throw new InvalidOperationException("Falló la espera de prueba.");
            if (paused)
                WaitHandle.WaitAny([token.WaitHandle, wake]);
            else
                NowUs = deadlineUs;
        }
        public void Dispose() { }
    }

    private sealed class Safety : ISessionSafety
    {
        public bool Available => true;
        public void Verify() { }
    }

    private sealed class TestDevice(TestClock clock) : IInputOutput, ICursorControl
    {
        public ConcurrentQueue<Entry> Entries { get; } = new();
        public int FailPress { get; init; }
        public int FailRelease { get; init; }
        public InputBinding? AlreadyPressed { get; init; }
        public ScreenPoint Position { get; private set; }
        public bool Confined { get; private set; }
        public bool Contains(ScreenPoint point) => true;
        public void Move(ScreenPoint point) => Position = point;
        public ICursorConfinement Confine(ScreenPoint point, Action verifySafety)
        {
            verifySafety();
            Move(point);
            Confined = true;
            return new Lease(this);
        }

        private sealed class Lease(TestDevice device) : ICursorConfinement
        {
            public void Verify() { }
            public void Dispose() => device.Confined = false;
        }

        public void Press(InputBinding input)
        {
            if (input == AlreadyPressed) throw new InputAlreadyPressedException();
            if (input.Code == FailPress) throw new InvalidOperationException("Falló la pulsación de prueba.");
            Entries.Enqueue(new(clock.NowUs, "+", input, Position));
        }

        public void Release(InputBinding input)
        {
            if (input.Code == FailRelease) throw new InvalidOperationException("Falló la liberación de prueba.");
            Entries.Enqueue(new(clock.NowUs, "-", input, Position));
        }

        public void Scroll(WheelDirection direction) =>
            Entries.Enqueue(new(clock.NowUs, "+", InputBinding.Wheel(direction), Position));
    }
}
