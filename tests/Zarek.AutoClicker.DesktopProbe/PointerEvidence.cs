using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Engine.MultiAction;
using Zarek.AutoClicker.Engine.Safety;
using Zarek.AutoClicker.Windows.Cursor;
using Zarek.AutoClicker.Windows.Input.Injection;
using Zarek.AutoClicker.Windows.Timing;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class PointerEvidence
{
    public static int Run(string path, bool hardware = false)
    {
        var app = new Application();
        var target = new Window
        {
            Title = "ZAREK · Receptor local para ratón", Width = 760, Height = 510, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new TextBlock
            {
                Text = "Validación local de ratón y teclado\nConserva el foco y deja libres el ratón y el teclado unos segundos.",
                Margin = new Thickness(28), FontSize = 20, TextWrapping = TextWrapping.Wrap
            }
        };
        var rows = new List<object>();
        target.Loaded += async (_, _) =>
        {
            string? failure = null;
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Measure(target, rows, hardware);
            }
            catch (Exception error) { failure = error.Message; }
            File.WriteAllText(path, JsonSerializer.Serialize(new { rows, failure }, new JsonSerializerOptions { WriteIndented = true }));
            app.Shutdown(failure is null ? 0 : 1);
        };
        return app.Run(target);
    }

    private static async Task Measure(Window target, List<object> rows, bool hardware)
    {
        var hwnd = new WindowInteropHelper(target).Handle;
        target.Activate();
        await Until(() => GetForegroundWindow() == hwnd, seconds: 40);
        using var registration = new Zarek.AutoClicker.Windows.Input.Hotkeys.HotkeyRegistration(hwnd);
        if (registration.ReserveEmergency() is { } unavailable)
            throw new InvalidOperationException(unavailable);
        var received = new List<Received>();
        HwndSource.FromHwnd(hwnd).AddHook((nint h, int message, nint w, nint l, ref bool handled) =>
        {
            var code = message switch
            {
                0x201 or 0x202 or 0x203 => 1, 0x204 or 0x205 or 0x206 => 2,
                0x207 or 0x208 or 0x209 => 3, 0x20B or 0x20C or 0x20D => 3 + (int)((long)w >> 16),
                0x20A => (short)((long)w >> 16) > 0 ? 7 : 8,
                0x100 or 0x101 => (int)w,
                _ => 0
            };
            if (code != 0)
                received.Add(new(code, message is not (0x202 or 0x205 or 0x208 or 0x20C or 0x101), (short)(long)l, (short)((long)l >> 16)));
            return 0;
        });
        if (hardware)
        {
            registration.ReleaseEmergency();
            await PointerButtonEvidence.Run(target, rows, () => received.Count(x => x.Down), received.Clear,
                (code, down) => received.Count(x => x.Code == code && x.Down == down));
            return;
        }

        var cursor = new WindowsCursor();
        var origin = cursor.Position;
        var center = Screen(target, 380, 255);
        var second = Screen(target, 465, 300);
        var safety = new SessionSafety(() => registration.EmergencyRegistered && GetForegroundWindow() == hwnd);
        var output = new LocalOutput(hwnd, cursor);
        var engine = new MultiActionEngine(() => new WaitableSessionClock(), output, cursor);
        var heartbeat = new DispatcherTimer(TimeSpan.FromMilliseconds(75), DispatcherPriority.Background,
            (_, _) => safety.Beat(), target.Dispatcher);
        void StopWhenHidden(object? s, EventArgs e) { safety.Invalidate(); _ = engine.Stop(StopReason.Safety); }
        target.Deactivated += StopWhenHidden;
        try
        {
            foreach (var (interval, hold) in new[] { (8_000, 8_000), (8_000, 2_000), (10_000, 8_000), (100_000, 8_000), (500_000, 8_000) })
            {
                cursor.Move(center);
                var count = interval == 500_000 ? 3 : interval == 100_000 ? 6 : 32;
                await Trial($"Izquierdo {interval / 1000} ms, pulsación {hold / 1000} ms",
                    [Action("Izquierdo", InputBinding.Mouse(MouseButton.Left), interval, hold, count)]);
            }
            var all = new[] { InputBinding.Key('1'), InputBinding.Key('6'), InputBinding.Key('B'),
                InputBinding.Mouse(MouseButton.Left), InputBinding.Mouse(MouseButton.Right), InputBinding.Mouse(MouseButton.Middle),
                InputBinding.Mouse(MouseButton.X1), InputBinding.Mouse(MouseButton.X2), InputBinding.Wheel(WheelDirection.Down) };
            await Trial("Concurrente mixto",
                all.Select((item, index) => Action($"Entrada {index + 1}", item, 85_000 + index * 5_000, 3_000, 6)
                    with { Position = item.IsPointer ? PositionMode.Fixed : PositionMode.Current, Point = index % 2 == 0 ? center : second }).ToArray());
            var mouse = Action("Izquierdo fijo", InputBinding.Mouse(MouseButton.Left), 700_000, 500_000, 12)
                with { Position = PositionMode.Fixed, Point = second, LockCursor = true };
            var before = Clip();
            MultiActionDefinition[] holds = [mouse, .. new[] { '1', '6', 'B' }.Select(key =>
                Action($"Tecla {key}", InputBinding.Key(key), 700_000, 500_000, 12))];
            await Trial("Confinamiento y emergencia", holds, interrupt: async () =>
            {
                await Until(() => received.Count(x => x.Down) >= holds.Length);
                if (Clip() != new Bounds(second.X, second.Y, second.X + 1, second.Y + 1))
                    throw new InvalidOperationException("El cursor no se confinó en la posición de prueba.");
                await engine.Stop(StopReason.Emergency);
                if (Clip() != before)
                    throw new InvalidOperationException("No se recuperó la restricción anterior del cursor.");
            });
            cursor.Move(center);
            await Trial("Seguir cursor", [Action("Izquierdo", InputBinding.Mouse(MouseButton.Left), 100_000, 5_000, 9)],
                interrupt: async () => { await Until(() => received.Count(x => x.Down) >= 3); cursor.Move(second); });
            registration.ReleaseEmergency();
            await PointerButtonEvidence.Run(target, rows, () => received.Count(x => x.Down), received.Clear);
        }
        finally
        {
            heartbeat.Stop();
            await engine.Stop();
            target.Deactivated -= StopWhenHidden;
            if (GetForegroundWindow() == hwnd) cursor.Move(origin);
        }

        async Task Trial(string title, MultiActionDefinition[] actions, Func<Task>? interrupt = null)
        {
            received.Clear();
            output.Reset();
            safety.Enable();
            var error = engine.Start(new(actions), actions.Select(x => x.Id).ToArray(), safety, 500_000);
            if (error is null)
            {
                if (interrupt is not null) await interrupt();
                await Until(() => !engine.Busy);
                await Task.Delay(70);
            }
            var results = actions.Select(action =>
            {
                var key = action.Output!.Value;
                var code = key.Kind == InputKind.Wheel ? key.Code + 6 : key.Code;
                var list = received.Where(x => x.Code == code).ToArray();
                return new { action.Name, requested = action.Count, down = list.Count(x => x.Down),
                    up = list.Count(x => !x.Down), wheel = key.IsDiscrete, locations = key.IsPointer && !key.IsDiscrete ?
                        list.Where(x => x.Down).Select(x => new { x.X, x.Y }).Distinct().ToArray() : null,
                    stats = engine.Snapshot.Actions.SingleOrDefault(x => x.Id == action.Id) };
            }).ToArray();
            rows.Add(new { title, error = error ?? engine.Snapshot.Error, reason = engine.Snapshot.Reason.ToString(),
                results, releases = output.NativeReleases });
            var interrupted = engine.Snapshot.Reason == StopReason.Emergency;
            if (error is not null || engine.Snapshot.Error is not null ||
                results.Any(item => item.down != (interrupted ? 1 : item.requested) ||
                    item.up != (item.wheel ? 0 : interrupted ? 1 : item.requested)))
                throw new InvalidOperationException($"La ventana local recibió una cantidad incorrecta de eventos en {title}.");
            if (title == "Seguir cursor" && results[0].locations?.Length != 2)
                throw new InvalidOperationException("El receptor no recibió clics en las dos posiciones del cursor.");
        }
    }

    private static MultiActionDefinition Action(string name, InputBinding input, long interval, long hold, int count) =>
        new(Guid.NewGuid(), name, Output: input, IntervalUs: interval, HoldUs: hold, Repeat: RepeatMode.Count, Count: count);
    private static ScreenPoint Screen(Window window, double x, double y)
    {
        var result = window.PointToScreen(new Point(x, y));
        return new((int)result.X, (int)result.Y);
    }

    private static async Task Until(Func<bool> ready, int seconds = 5)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while (!ready()) await Task.Delay(5, timeout.Token);
    }

    internal static bool IsOver(nint window, ScreenPoint point) =>
        WindowFromPoint(new PointNative(point.X, point.Y)) == window;

    private sealed class LocalOutput(nint hwnd, WindowsCursor cursor) : IInputOutput
    {
        private readonly SendInputOutput output = new();
        public int NativeReleases { get; private set; }
        public void Reset() => NativeReleases = 0;
        private void Verify(bool pointer)
        {
            var point = cursor.Position;
            if (GetForegroundWindow() != hwnd || pointer && !IsOver(hwnd, point))
                throw new InvalidOperationException("El envío quedó fuera de la ventana local autorizada.");
        }

        public void Press(InputBinding binding) { Verify(binding.IsPointer); output.Press(binding); }
        public void Release(InputBinding binding) { output.Release(binding); NativeReleases++; }
        public void Scroll(WheelDirection direction) { Verify(true); output.Scroll(direction); }
    }

    private sealed record Received(int Code, bool Down, int X, int Y);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct PointNative(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Bounds(int Left, int Top, int Right, int Bottom);
    private static Bounds Clip() => GetClipCursor(out var value) ? value : throw new InvalidOperationException("No se pudo consultar ClipCursor.");
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(PointNative point);
    [DllImport("user32.dll")] private static extern bool GetClipCursor(out Bounds rectangle);
}
