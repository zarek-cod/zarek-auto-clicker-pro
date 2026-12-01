using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Engine.Autoclicker;
using Zarek.AutoClicker.Engine.Safety;
using Zarek.AutoClicker.Windows.Cursor;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;
using Zarek.AutoClicker.Windows.Input.Injection;
using Zarek.AutoClicker.Windows.Timing;
using SelectionMode = Zarek.AutoClicker.Windows.Input.Capture.SelectionMode;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class Program
{
    private static readonly InputBinding TestKey = InputBinding.Key(0x78, 0x43);
    private static readonly InputBinding TestMouse = InputBinding.Mouse(MouseButton.Left);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--cursor-watch")
            return CursorWatchdog.Run(args);
        if (args.Length == 2 && args[0] == "--visual")
            return VisualEvidence.Run(args[1]);
        if (args.Length == 2 && args[0] == "--multi-visual")
            return VisualEvidence.Run(args[1], multi: true);
        if (args.Length == 2 && args[0] == "--timing")
            return TimingEvidence.Run(args[1]);
        if (args.Length == 2 && args[0] == "--multi-load")
            return MultiActionEvidence.Simulated(args[1]);
        if (args.Length == 2 && args[0] == "--multi-native")
            return MultiActionEvidence.Native(args[1]);
        if (args.Length == 2 && args[0] == "--multi-pointer")
            return PointerEvidence.Run(args[1]);
        if (args.Length == 2 && args[0] == "--critical-native")
            return PointerEvidence.Run(args[1], critical: true);
        if (args.Length == 2 && args[0] == "--critical-visual")
            return VisualEvidence.Run(args[1], critical: true);
        if (args.Length == 2 && args[0] == "--multi-hardware")
            return PointerEvidence.Run(args[1], hardware: true);
        if (args.Length == 2 && args[0] == "--multi-fix-visual")
            return VisualEvidence.Run(args[1], multi: true, fix: true);
        if (args.Length != 1)
            return 2;

        var app = new Application();
        var report = new List<string>();
        var target = new TextBlock { Text = "Ventana local de validación de ZAREK\nConserva esta ventana en primer plano durante la prueba.",
            Margin = new Thickness(32), FontSize = 18, TextWrapping = TextWrapping.Wrap };
        var window = new Window { Title = "ZAREK · Validación local", Width = 620, Height = 380,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = target, Topmost = true };
        window.Loaded += async (_, _) =>
        {
            var result = 0;
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Run(window, report);
                target.Text = "Validación completada.";
                report.Add("Resultado: correcto");
            }
            catch (Exception error)
            {
                result = 1;
                report.Add($"Resultado: error. {error.Message}");
            }
            File.WriteAllLines(args[0], report);
            app.Shutdown(result);
        };
        return app.Run(window);
    }

    private static async Task Run(Window window, List<string> report)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        using var registration = new HotkeyRegistration(hwnd);
        Require(registration.SessionNotifications, "Windows rechazó las notificaciones de sesión.");
        var reserved = registration.ReserveEmergency();
        Require(reserved is null, reserved ?? "");
        using (var other = new HwndSource(new HwndSourceParameters("Zarek: prueba de conflicto")))
        using (var competitor = new HotkeyRegistration(other.Handle))
            Require(competitor.Probe(InputBinding.Emergency) is not null, "No se detectó la reserva del otro HWND.");
        report.Add("Reserva real de emergencia y conflicto con otro HWND: correctos.");

        var source = HwndSource.FromHwnd(hwnd);
        int downs = 0, ups = 0, injected = 0;
        source.AddHook((nint h, int message, nint w, nint l, ref bool handled) =>
        {
            if (message == 0x100 && w == TestKey.Code || message is 0x201 or 0x203) downs++;
            if (message == 0x101 && w == TestKey.Code || message == 0x202) ups++;
            return 0;
        });

        using var observer = new PhysicalInput();
        var selection = new CaptureSelection(SelectionMode.Control, TimeProvider.System);
        var accepted = false;
        observer.Received = value =>
        {
            if (value.Injected) injected++;
            if (selection.Observe(value).Status == SelectionStatus.Assigned) accepted = true;
            return false;
        };
        Require(observer.Start(), "No se pudo instalar el observador nativo.");

        var safety = new SessionSafety();
        var cursor = new WindowsCursor();
        var original = cursor.Position;
        var targetPoint = window.PointToScreen(new Point(window.ActualWidth / 2, window.ActualHeight / 2));
        var point = new ScreenPoint((int)targetPoint.X, (int)targetPoint.Y);
        var output = new LocalOutput(hwnd, point);
        var engine = new AutomationEngine(() => new WaitableSessionClock(), output, cursor);
        var tick = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
        {
            if (GetForegroundWindow() == hwnd)
                safety.Beat();
            else
            {
                safety.Invalidate();
                _ = engine.Stop(StopReason.Safety);
            }
        }, window.Dispatcher);
        using var process = Process.GetCurrentProcess();

        var options = new AutomationOptions(TestKey, InputBinding.Key(0x75), InputBinding.Key(0x76),
            100_000, 8_000, 0, 0, Repeat: RepeatMode.Count, Count: 30);

        try
        {
            var idleAt = process.TotalProcessorTime;
            var idle = Stopwatch.StartNew();
            await Task.Delay(3000);
            process.Refresh();
            report.Add($"Sonda inactiva: {idle.Elapsed.TotalSeconds:F2} s; CPU {(process.TotalProcessorTime - idleAt).TotalMilliseconds:F1} ms; memoria residente {process.WorkingSet64 / 1048576d:F1} MiB.");
            await Trial("Teclado, 100 ms", options, 30, 30);
            await Trial("Teclado, 20 ms", options with { IntervalUs = 20_000, HoldUs = 2_000, Count = 100 }, 100, 100);
            await Trial("Teclado, 5 ms", options with { IntervalUs = 5_000, HoldUs = 1_000, Count = 240 }, 240, 240);
            await Trial("Ratón, clic doble fijo", options with { Output = TestMouse, Position = PositionMode.Fixed,
                Point = point, DoubleClick = true, Count = 6 }, 6, 12);

            var clipBefore = Clip();
            var mouse = options with { Output = TestMouse, Position = PositionMode.Fixed, Point = point, LockCursor = true,
                Count = 1, HoldUs = 100_000, IntervalUs = 160_000 };
            await Trial("Ratón, bloqueo y liberación normal", mouse, 1, 1);
            Require(clipBefore == Clip(), "El bloqueo no se liberó.");
            report.Add("ClipCursor recuperó los límites previos tras completar la sesión.");

            downs = ups = 0;
            output.Starts.Clear();
            safety.Enable();
            Require(engine.Start(mouse with { HoldUs = 1_000_000, IntervalUs = 1_200_000 }, safety, HotkeyRegistration.DoubleClickWindowUs),
                "La sesión de cancelación no inició.");
            var timeout = Stopwatch.StartNew();
            while (downs == 0 && engine.Snapshot.State is EngineState.Armed or EngineState.Running && timeout.ElapsedMilliseconds < 1800)
                await Task.Delay(5);
            Require(downs == 1, engine.Snapshot.Error ?? "El destino local no recibió la pulsación inicial.");
            Require(Clip() == new ClipRect(point.X, point.Y, point.X + 1, point.Y + 1),
                "La restricción no estaba aplicada durante la pulsación.");
            await engine.Stop(StopReason.Emergency);
            await Task.Delay(80);
            Require(ups == 1 && Clip() == clipBefore && engine.Snapshot.Reason == StopReason.Emergency,
                "La cancelación no liberó la pulsación y el cursor.");
            report.Add("Pulsación interrumpida y cursor liberado al invocar la parada del motor.");

            Require(injected > 0 && !accepted, "Las entradas inyectadas no se filtraron correctamente.");
            report.Add($"Observador Win32: {injected} eventos inyectados reconocidos y descartados por la captura.");
        }
        finally
        {
            await engine.Stop();
            tick.Stop();
            if (GetForegroundWindow() == hwnd)
                cursor.Move(original);
        }

        async Task Trial(string label, AutomationOptions trial, int actions, int pulses)
        {
            downs = ups = 0;
            output.Starts.Clear();
            var cpuBefore = process.TotalProcessorTime;
            var wall = Stopwatch.StartNew();
            safety.Enable();
            Require(engine.Start(trial, safety, HotkeyRegistration.DoubleClickWindowUs), $"{label}: no se pudo iniciar.");
            while (engine.Snapshot.State is EngineState.Running or EngineState.Armed or EngineState.Stopping &&
                wall.ElapsedMilliseconds < 8_000)
                await Task.Delay(10);
            await Task.Delay(100);
            var metrics = engine.Snapshot;
            var milliseconds = wall.Elapsed.TotalMilliseconds;
            process.Refresh();
            var cpu = (process.TotalProcessorTime - cpuBefore).TotalMilliseconds;
            Require(metrics.Actions == actions && metrics.Pulses == pulses && downs == pulses && ups == pulses,
                $"{label}: motor {metrics.Actions}/{metrics.Pulses}; ventana {downs}/{ups}. {metrics.Error}");
            var intervals = output.Starts.Zip(output.Starts.Skip(1), (first, second) => 1_000d * (second - first) / Stopwatch.Frequency)
                .Order().ToArray();
            var precision = intervals.Length > 0
                ? $"; p50 {Percentile(intervals, 0.50):F3} ms; p95 {Percentile(intervals, 0.95):F3} ms"
                : string.Empty;
            report.Add($"{label}: {actions} acciones, {downs}/{ups} eventos de inicio/fin recibidos{precision}; {milliseconds:F0} ms; CPU {cpu:F1} ms; residente {process.WorkingSet64 / 1048576d:F1} MiB.");
        }
    }

    private static double Percentile(double[] sorted, double p) => sorted[(int)Math.Ceiling(sorted.Length * p) - 1];
    private static void Require(bool passed, string message) { if (!passed) throw new InvalidOperationException(message); }
    private static ClipRect Clip() => GetClipCursor(out var rectangle) ? rectangle : throw new InvalidOperationException("No se pudo leer ClipCursor.");

    private sealed class LocalOutput(nint window, ScreenPoint point) : IInputOutput
    {
        private readonly SendInputOutput output = new();
        private readonly WindowsCursor cursor = new();
        public List<long> Starts { get; } = [];
        public void Press(InputBinding input)
        {
            Require(GetForegroundWindow() == window &&
                (input.Kind != InputKind.Mouse || cursor.Position == point),
                "La ventana local perdió el foco o el cursor salió de su zona de prueba.");
            Starts.Add(Stopwatch.GetTimestamp());
            output.Press(input);
        }
        public void Release(InputBinding input) => output.Release(input);
        public void Scroll(WheelDirection direction)
        {
            Require(GetForegroundWindow() == window && cursor.Position == point,
                "La rueda requiere la ventana local y el punto de prueba.");
            Starts.Add(Stopwatch.GetTimestamp());
            output.Scroll(direction);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ClipRect(int Left, int Top, int Right, int Bottom);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetClipCursor(out ClipRect rectangle);
}
