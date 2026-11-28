using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Input.Hotkeys;
using Zarek.AutoClicker.Windows.Input.Injection;
using Zarek.AutoClicker.Windows.Timing;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class TimingEvidence
{
    private static readonly InputBinding TestKey = InputBinding.Key(0x78, 0x43);
    private static readonly long[] Intervals = [100_000, 50_000, 20_000, 10_000, 5_000, 2_000, 1_000, 500];

    public static int Run(string path)
    {
        var app = new Application();
        var status = new TextBlock { FontSize = 18, Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap };
        var target = new Window { Title = "ZAREK · Medición local de intervalos", Content = status, Width = 600,
            Height = 305, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        target.Loaded += async (_, _) =>
        {
            var report = new List<string>();
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Measure(new WindowInteropHelper(target).Handle, status, report);
                File.WriteAllLines(path, report);
                app.Shutdown(0);
            }
            catch (Exception error)
            {
                report.Add(error.Message);
                File.WriteAllLines(path, report);
                app.Shutdown(1);
            }
        };
        return app.Run(target);
    }

    private static async Task Measure(nint window, TextBlock status, List<string> report)
    {
        var received = new List<long>();
        int ups = 0, wheelUp = 0, wheelDown = 0;
        HwndSource.FromHwnd(window).AddHook((nint _, int message, nint key, nint _, ref bool _) =>
        {
            if (message == 0x100 && key == TestKey.Code) received.Add(Stopwatch.GetTimestamp());
            if (message == 0x101 && key == TestKey.Code) ups++;
            if (message == 0x20A)
            {
                if (unchecked((short)((long)key >> 16)) > 0) wheelUp++;
                else wheelDown++;
            }
            return 0;
        });

        var transport = new SendInputOutput();
        var tripped = StopReason.None;
        var guard = EmergencyMonitor.Open(reason => tripped = reason);
        using (guard.Monitor)
        {
            if (guard.Monitor is not { } monitor || !monitor.Available)
                throw new InvalidOperationException(guard.Error ?? "La reserva de emergencia de la sonda falló.");
            var keys = new[] { InputBinding.Key(0xA2, 0x1D), InputBinding.Key(0xA0, 0x2A), InputBinding.Key(0x79, 0x44) };
            if (GetForegroundWindow() != window)
                throw new InvalidOperationException("La sonda requiere primer plano antes del ensayo.");
            var pressed = new List<InputBinding>();
            try
            {
                foreach (var key in keys)
                {
                    transport.Press(key);
                    pressed.Add(key);
                }
                await Task.Delay(65);
            }
            finally
            {
                foreach (var key in pressed.AsEnumerable().Reverse())
                    transport.Release(key);
            }
            report.Add($"Ctrl+Shift+F10 inyectada: reserva vigente={monitor.Available}; resultado={tripped}.");
        }

        var source = HwndSource.FromHwnd(window);
        var target = ((FrameworkElement)source.RootVisual).PointToScreen(new Point(210, 150));
        if (GetForegroundWindow() == window && WindowFromPoint(new((int)target.X, (int)target.Y)) == window && GetCursorPos(out var previous))
        {
            try
            {
                SetCursorPos((int)target.X, (int)target.Y);
                await Task.Delay(85);
                if (GetForegroundWindow() != window)
                    throw new InvalidOperationException("La sonda perdió el foco antes de probar la rueda.");
                transport.Scroll(WheelDirection.Up);
                await Task.Delay(85);
                if (GetForegroundWindow() != window)
                    throw new InvalidOperationException("La sonda perdió el foco antes de probar la rueda.");
                transport.Scroll(WheelDirection.Down);
                await Task.Delay(85);
                report.Add($"Rueda en ventana de sonda: arriba={wheelUp}; abajo={wheelDown}.");
            }
            finally { if (GetForegroundWindow() == window) SetCursorPos(previous.X, previous.Y); }
        }

        report.Add("intervalo_us,hold_us,enviadas,recibidas,subidas_recibidas,p50_ms,p95_ms,hz_enviados,hz_recibidos,cpu_ms,pared_ms,residente_mib,privada_mib,hilos,estado");
        using var process = Process.GetCurrentProcess();
        foreach (var interval in Intervals)
        {
            status.Text = $"Medición local: {interval / 1000d:0.###} ms\nLa sonda envía F9 solo mientras esta ventana conserve el primer plano.";
            received.Clear();
            ups = 0;
            var hold = interval >= 2_000 ? 1_000 : interval / 3;
            int count = (int)Math.Clamp(1_600_000 / interval, 16, 1000);
            var starts = new List<long>(count);
            var cpuBefore = process.TotalProcessorTime;
            var wall = Stopwatch.StartNew();
            string error = await Task.Factory.StartNew(() =>
            {
                try
                {
                    using var clock = new WaitableSessionClock();
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    var due = clock.NowUs;
                    for (var i = 0; i < count; i++)
                    {
                        clock.WaitUntil(due, deadline.Token);
                        if (GetForegroundWindow() != window)
                            return "Primer plano perdido";
                        var timestamp = Stopwatch.GetTimestamp();
                        var began = clock.NowUs;
                        transport.Press(TestKey);
                        try
                        {
                            starts.Add(timestamp);
                            clock.WaitUntil(clock.NowUs + hold, deadline.Token);
                        }
                        finally { transport.Release(TestKey); }
                        due += interval;
                        if (due < began + interval * 3 / 4 || due < clock.NowUs)
                            due = Math.Max(began + interval, clock.NowUs);
                    }
                    return "Correcto";
                }
                catch (Exception ex) { return ex.GetType().Name; }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            await Task.Delay(80);
            process.Refresh();
            var cpu = process.TotalProcessorTime - cpuBefore;
            var intervals = starts.Zip(starts.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds).Order().ToArray();
            double p50 = Quantile(intervals, 0.50), p95 = Quantile(intervals, 0.95);
            report.Add(FormattableString.Invariant($"{interval},{hold},{starts.Count},{received.Count},{ups},{p50:F3},{p95:F3},{Rate(starts):F1},{Rate(received):F1},{cpu.TotalMilliseconds:F1},{wall.Elapsed.TotalMilliseconds:F1},{process.WorkingSet64 / 1048576d:F1},{process.PrivateMemorySize64 / 1048576d:F1},{process.Threads.Count},{error}"));
            if (error == "Primer plano perdido")
                throw new InvalidOperationException(error);
        }
    }

    private static double Quantile(double[] samples, double p) => samples.Length > 0 ? samples[(int)Math.Ceiling(samples.Length * p) - 1] : double.NaN;
    private static double Rate(List<long> samples) => samples.Count > 1 ? (samples.Count - 1) / Stopwatch.GetElapsedTime(samples[0], samples[^1]).TotalSeconds : double.NaN;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PointNative(int X, int Y);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(PointNative point);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointNative point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
}
