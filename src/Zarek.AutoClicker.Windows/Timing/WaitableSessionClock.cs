using System.Diagnostics;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Timing;

public sealed class WaitableSessionClock : ISessionClock
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly EventWaitHandle? timer;
    private readonly WaitHandle[] handles = new WaitHandle[2];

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
        }
        else
            handle.Dispose();
    }

    public long NowUs => clock.Elapsed.Ticks / 10;

    public void WaitUntil(long deadlineUs, CancellationToken cancellationToken)
    {
        handles[0] = cancellationToken.WaitHandle;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = deadlineUs - NowUs;
            if (remaining <= 0)
                return;

            var due = -remaining * 10;
            if (timer is not null && Native.SetWaitableTimer(timer.SafeWaitHandle, ref due, 0, 0, 0, false))
                WaitHandle.WaitAny(handles);
            else
                handles[0].WaitOne((int)Math.Min((remaining + 999) / 1000, int.MaxValue - 1L));
        }
    }

    public void Dispose() => timer?.Dispose();
}
