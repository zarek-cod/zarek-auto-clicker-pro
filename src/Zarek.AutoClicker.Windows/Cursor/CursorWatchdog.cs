using System.Diagnostics;
using System.Globalization;
using Zarek.AutoClicker.Core.Models;

namespace Zarek.AutoClicker.Windows.Cursor;

public sealed class CursorWatchdog : IDisposable
{
    private readonly EventWaitHandle done;
    private readonly EventWaitHandle recover;
    private CursorWatchdog(EventWaitHandle done, EventWaitHandle recover) => (this.done, this.recover) = (done, recover);

    internal static CursorWatchdog Start(ScreenPoint point)
    {
        var nonce = Guid.NewGuid().ToString("N");
        using var ready = NewSignal(nonce, "ready");
        var guard = new CursorWatchdog(NewSignal(nonce, "done"), NewSignal(nonce, "recover"));
        try
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException();
            var launch = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
            launch.ArgumentList.Add("--cursor-watch");
            launch.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            launch.ArgumentList.Add(nonce);
            launch.ArgumentList.Add(point.X.ToString(CultureInfo.InvariantCulture));
            launch.ArgumentList.Add(point.Y.ToString(CultureInfo.InvariantCulture));
            using var process = Process.Start(launch);
            if (process is null || !ready.WaitOne(TimeSpan.FromSeconds(3)) || process.HasExited)
                throw new InvalidOperationException();
            return guard;
        }
        catch
        {
            guard.Dispose();
            throw new InvalidOperationException("No se pudo iniciar la protección independiente del cursor.");
        }
    }

    public static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[1], out var ownerId) ||
            !Guid.TryParseExact(args[2], "N", out _) || !int.TryParse(args[3], out var x) ||
            !int.TryParse(args[4], out var y) || x == int.MaxValue || y == int.MaxValue)
            return 2;
        try
        {
            using var owner = Process.GetProcessById(ownerId);
            using var ownerWait = new EventWaitHandle(false, EventResetMode.ManualReset);
            ownerWait.SafeWaitHandle = new(owner.Handle, ownsHandle: false);
            using var ready = EventWaitHandle.OpenExisting(Name(args[2], "ready"));
            using var done = EventWaitHandle.OpenExisting(Name(args[2], "done"));
            using var recover = EventWaitHandle.OpenExisting(Name(args[2], "recover"));
            ready.Set();
            if (WaitHandle.WaitAny([done, ownerWait, recover]) == 0)
                return 0;
            var target = WindowsCursor.At(new(x, y));
            for (var attempt = 0; attempt < 50; attempt++)
            {
                if (WindowsCursor.ReleaseOwned(target))
                    return 0;
                Thread.Sleep(100);
            }
            return 1;
        }
        catch { return 1; }
    }

    private static EventWaitHandle NewSignal(string nonce, string suffix) =>
        new(false, EventResetMode.ManualReset, Name(nonce, suffix));
    private static string Name(string nonce, string suffix) => $@"Local\Zarek.Cursor.{nonce}.{suffix}";

    internal void RequestRelease()
    {
        recover.Set();
        recover.Dispose();
        done.Dispose();
    }

    public void Dispose()
    {
        done.Set();
        done.Dispose();
        recover.Dispose();
    }
}
