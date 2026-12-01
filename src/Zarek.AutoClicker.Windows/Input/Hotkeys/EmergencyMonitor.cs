using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Input.Hotkeys;

public sealed class EmergencyMonitor : IDisposable
{
    private readonly TaskCompletionSource<HotkeyProbeResult> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action<StopReason> stop;
    private readonly Thread thread;
    private uint threadId;
    private int available, closing;

    private EmergencyMonitor(Action<StopReason> stop)
    {
        this.stop = stop;
        thread = new Thread(Listen) { IsBackground = true, Name = "Zarek: parada de emergencia" };
        thread.Start();
    }

    public bool Available => Volatile.Read(ref available) != 0;

    public static (EmergencyMonitor? Monitor, string? Error, int? WindowsCode) Open(Action<StopReason> stop)
    {
        var monitor = new EmergencyMonitor(stop);
        if (monitor.ready.Task.Wait(TimeSpan.FromSeconds(2)) && monitor.ready.Task.Result.Error is null && monitor.Available)
            return (monitor, null, null);
        var failure = monitor.ready.Task.IsCompletedSuccessfully ? monitor.ready.Task.Result : default;
        monitor.Dispose();
        return (null, failure.Error ?? "La supervisión de emergencia no respondió a tiempo.", failure.WindowsCode);
    }

    private void Listen()
    {
        var combination = InputBinding.Emergency;
        using var input = new PhysicalInput();
        var signal = new EmergencySignal();
        input.Track = key => key.IsModifier || key.SameControl(combination);
        input.Received = value => { Trip(signal.Observe(value)); return false; };
        input.Failed = () => Trip(StopReason.Safety);
        var registered = false;
        try
        {
            Native.PeekMessage(out _, 0, 0, 0, 0);
            Volatile.Write(ref threadId, Native.GetCurrentThreadId());
            if (Volatile.Read(ref closing) != 0)
                return;
            if (!input.StartKeyboardOnly())
            {
                ready.TrySetResult(new("Windows no permitió vigilar la parada de emergencia física."));
                return;
            }
            registered = Native.RegisterHotKey(0, HotkeyRegistration.EmergencyId,
                (uint)combination.Modifiers | 0x4000, (uint)combination.Code);
            if (!registered)
            {
                var windowsCode = Marshal.GetLastWin32Error();
                ready.TrySetResult(new($"No se pudo registrar {HotkeyRegistration.Describe(combination)} (Windows {windowsCode}).", windowsCode));
                return;
            }
            Volatile.Write(ref available, 1);
            ready.TrySetResult(default);
            while (Volatile.Read(ref closing) == 0 && Native.GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (message.Message == 0x0312 && message.WParam == HotkeyRegistration.EmergencyId)
                    Trip(signal.OnRegisteredMessage(message.Time));
                else
                    Native.DispatchMessage(in message);
            }
        }
        catch (Exception error)
        {
            ready.TrySetResult(new($"Falló la supervisión de emergencia ({error.GetType().Name})."));
            Trip(StopReason.Safety);
        }
        finally
        {
            ready.TrySetResult(new("Se cerró el registro de emergencia."));
            if (registered)
                Native.UnregisterHotKey(0, HotkeyRegistration.EmergencyId);
            Trip(StopReason.Safety);
        }
    }

    private void Trip(StopReason reason)
    {
        if (reason != StopReason.None && Interlocked.Exchange(ref available, 0) == 1 &&
            Volatile.Read(ref closing) == 0)
            stop(reason);
    }

    public void Dispose()
    {
        Volatile.Write(ref closing, 1);
        Volatile.Write(ref available, 0);
        var id = Volatile.Read(ref threadId);
        if (id != 0)
            Native.PostThreadMessage(id, 0x0012, 0, 0);
        if (Thread.CurrentThread != thread)
            thread.Join(TimeSpan.FromSeconds(1));
    }
}
