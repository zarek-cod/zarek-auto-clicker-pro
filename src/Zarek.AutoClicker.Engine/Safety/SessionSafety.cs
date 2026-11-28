using System.Diagnostics;
using Zarek.AutoClicker.Core.Contracts;

namespace Zarek.AutoClicker.Engine.Safety;

public sealed class SessionSafety(Func<bool>? emergencyAvailable = null) : ISessionSafety
{
    private readonly long maximumSilence = Stopwatch.Frequency * 2;
    private long heartbeat;
    private int allowed;

    public bool Available => Volatile.Read(ref allowed) != 0 &&
        Stopwatch.GetTimestamp() - Interlocked.Read(ref heartbeat) <= maximumSilence &&
        (emergencyAvailable?.Invoke() ?? true);

    public void Enable()
    {
        Beat();
        Volatile.Write(ref allowed, 1);
    }

    public void Beat() => Interlocked.Exchange(ref heartbeat, Stopwatch.GetTimestamp());
    public void Invalidate() => Volatile.Write(ref allowed, 0);

    public void Verify()
    {
        if (!Available)
            throw new InvalidOperationException("La automatización se detuvo al perder la supervisión de seguridad.");
    }
}
