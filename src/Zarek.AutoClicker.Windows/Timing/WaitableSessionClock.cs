using System.Diagnostics;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Timing;

public sealed class WaitableSessionClock : ISessionClock
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly EventWaitHandle? timer;
    private readonly WaitHandle[] handles = new WaitHandle[2];
    private readonly WaitHandle[] interruptible = new WaitHandle[3];
    private readonly WaitHandle[] fallback = new WaitHandle[2];

    public WaitableSessionClock()
    {
        var handle = Native.CreateWaitableTimerEx(0, null, 2, 0x00100002);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            handle = Native.CreateWaitableTimerEx(0, null, 0, 0x00100002);
        }
        if (!handle.IsInvalid)
        {
            timer = new EventWaitHandle(false, EventResetMode.AutoReset);
            timer.SafeWaitHandle = handle;
            handles[1] = timer;
            interruptible[1] = timer;
        }
        else
            handle.Dispose();
    }

    public long NowUs => clock.Elapsed.Ticks / 10;

    public void WaitUntil(long deadlineUs, CancellationToken cancellationToken) =>
        Wait(deadlineUs, cancellationToken, null);

    public void WaitUntil(long deadlineUs, CancellationToken cancellationToken, WaitHandle wake) =>
        Wait(deadlineUs, cancellationToken, wake);

    private void Wait(long deadlineUs, CancellationToken cancellationToken, WaitHandle? wake)
    {
        handles[0] = cancellationToken.WaitHandle;
        interruptible[0] = handles[0];
        var signals = handles;
        if (wake is not null)
        {
            interruptible[2] = wake;
            fallback[0] = handles[0];
            fallback[1] = wake;
            signals = interruptible;
        }
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = deadlineUs - NowUs;
            if (remaining <= 0)
                return;

            var due = -remaining * 10;
            if (timer is not null && Native.SetWaitableTimer(timer.SafeWaitHandle, ref due, 0, 0, 0, false))
            {
                if (WaitHandle.WaitAny(signals) == 2)
                    return;
            }
            else if (wake is not null)
            {
                var result = WaitHandle.WaitAny(fallback, (int)Math.Min((remaining + 999) / 1000, int.MaxValue - 1L));
                if (result == 1)
                    return;
            }
            else
                handles[0].WaitOne((int)Math.Min((remaining + 999) / 1000, int.MaxValue - 1L));
        }
    }

    public void Dispose() => timer?.Dispose();
}
