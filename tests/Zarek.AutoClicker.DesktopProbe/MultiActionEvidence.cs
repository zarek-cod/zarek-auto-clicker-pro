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
using Zarek.AutoClicker.Engine.MultiAction;
using Zarek.AutoClicker.Windows.Cursor;
using Zarek.AutoClicker.Windows.Input.Injection;
using Zarek.AutoClicker.Windows.Timing;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class MultiActionEvidence
{
    private static readonly int[] Loads = [1, 3, 5, 10, 20, 50];
    private static readonly int[] Keys = [.. Enumerable.Range('A', 26), .. Enumerable.Range('0', 10),
        .. Enumerable.Range(0x60, 10), .. Enumerable.Range(0x70, 4)];

    public static int Simulated(string path) => Record(path, async results =>
    {
        foreach (var count in Loads)
        {
            var clock = new ModelClock();
            var device = new MeasuredDevice();
            results.Add(await Trial(count, device, () => clock, 200));
        }
    }).GetAwaiter().GetResult();

    public static int Native(string path)
    {
        var application = new Application();
        var window = new Window
        {
            Title = "ZAREK · Prueba local de Multiacción", Width = 650, Height = 290,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new TextBlock
            {
                Text = "Validación local de Multiacción\nMantén esta ventana en primer plano hasta que termine la prueba.",
                FontSize = 20, Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap
            },
            Topmost = true
        };
        window.Loaded += async (_, _) =>
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var code = await Record(path, async results =>
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (GetForegroundWindow() != hwnd)
                    throw new InvalidOperationException("La ventana de validación no tiene el foco. Presiona su barra de título y repite la prueba.");
                MeasuredDevice? device = null;
                HwndSource.FromHwnd(hwnd).AddHook((nint h, int message, nint w, nint l, ref bool handled) =>
                {
                    if (message is 0x100 or 0x101 && Keys.Contains((int)w))
                        device?.Received((int)w, message == 0x100);
                    return 0;
                });
                foreach (var count in Loads)
                {
                    device = new MeasuredDevice(hwnd);
                    results.Add(await Trial(count, device, () => new WaitableSessionClock(), 16));
                }
                var transfer = new MeasuredDevice(hwnd);
                device = transfer;
                var definition = Definitions(3, 1).Select(x => x with { IntervalUs = 1_200_000, HoldUs = 1_000_000 }).ToArray();
                var engine = new MultiActionEngine(() => new WaitableSessionClock(), transfer, new WindowsCursor());
                var beginError = engine.Start(new(definition), definition.Select(x => x.Id).ToArray(), transfer, 500_000);
                if (beginError is not null) throw new InvalidOperationException(beginError);
                long started;
                try
                {
                    await Until(() => transfer.Starts.Count == 3);
                    started = Stopwatch.GetTimestamp();
                    await engine.Stop(StopReason.Emergency);
                }
                finally { await engine.Stop(StopReason.Emergency); }
                var latency = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (engine.Snapshot.Reason != StopReason.Emergency || transfer.Up.Count != 3 || transfer.Held.Count != 0)
                    throw new InvalidOperationException("No se recibieron las tres liberaciones de emergencia.");
                results.Add(new { emergency = true, latencyMs = latency, released = transfer.Up.Count });
            });
            application.Shutdown(code);
        };
        return application.Run(window);
    }

    private static async Task<int> Record(string path, Func<List<object>, Task> run)
    {
        var results = new List<object>();
        string? error = null;
        try { await run(results); }
        catch (Exception exception) { error = exception.Message; }
        File.WriteAllText(path, JsonSerializer.Serialize(new { results, error }, new JsonSerializerOptions { WriteIndented = true }));
        return error is null ? 0 : 1;
    }

    private static MultiActionDefinition[] Definitions(int count, int repetitions) => Keys.Take(count).Select((key, index) =>
        new MultiActionDefinition(Guid.NewGuid(), $"Entrada {index + 1}", Output: InputBinding.Key(key),
            IntervalUs: 90_000 + (index % 5) * 6_000, HoldUs: 2_000 + (index % 7) * 2_000,
            DelayUs: (index % 3) * 1_000, Repeat: RepeatMode.Count, Count: repetitions)).ToArray();

    private static async Task<object> Trial(int count, MeasuredDevice device, Func<ISessionClock> timer, int repetitions)
    {
        var definitions = Definitions(count, repetitions);
        using var process = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        var idleThreads = process.Threads.Count;
        var observedThreads = idleThreads;
        var cpuBefore = process.TotalProcessorTime;
        var engine = new MultiActionEngine(timer, device, new WindowsCursor());
        if (engine.Start(new(definitions), definitions.Select(x => x.Id).ToArray(), device, 500_000) is { } error)
            throw new InvalidOperationException(error);
        try
        {
            if (device.Native)
            {
                await Task.Delay(180);
                process.Refresh();
                observedThreads = process.Threads.Count;
            }
            await Until(() => !engine.Busy);
        }
        finally { await engine.Stop(); }
        if (device.Native)
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var wall = clock.Elapsed.TotalMilliseconds;
        process.Refresh();
        var cpu = (process.TotalProcessorTime - cpuBefore).TotalMilliseconds;
        var metrics = engine.Snapshot.Actions.ToDictionary(x => x.Id);
        var actual = definitions.Select(action =>
        {
            var key = action.Output!.Value.Code;
            var metric = metrics[action.Id];
            var downs = device.Down.Where(x => x.Key == key).Select(x => x.At).ToArray();
            var ups = device.Up.Count(x => x == key);
            if (metric.Completed != repetitions || metric.Pulses != repetitions || device.Native && (downs.Length != repetitions || ups != repetitions))
                throw new InvalidOperationException($"Entrada de prueba {key}: motor {metric.Completed}/{metric.Pulses}, destino {downs.Length}/{ups}. {metric.Error ?? engine.Snapshot.Error}");
            return new
            {
                key, intervalUs = action.IntervalUs, holdUs = action.HoldUs, targetHz = metric.TargetHz, sentHz = metric.MeasuredHz,
                receivedHz = downs.Length < 2 ? (double?)null : (downs.Length - 1) / Stopwatch.GetElapsedTime(downs[0], downs[^1]).TotalSeconds,
                metric.Completed, metric.Pulses, receivedDown = device.Native ? (int?)downs.Length : null,
                receivedUp = device.Native ? (int?)ups : null, metric.Skipped, metric.MaxLatenessUs
            };
        }).ToArray();
        if (device.Held.Count != 0 || device.Starts.Count != count * repetitions)
            throw new InvalidOperationException("El adaptador conservó entradas de prueba sin liberar.");
        return new
        {
            native = device.Native, count, repetitions, wallMs = wall, cpuMs = cpu,
            workingMiB = process.WorkingSet64 / 1048576d, privateMiB = process.PrivateMemorySize64 / 1048576d,
            idleThreads, observedThreads, targetHz = actual.Sum(x => x.targetHz), sentHz = actual.Sum(x => x.sentHz),
            receivedHz = device.Native ? (double?)actual.Sum(x => x.receivedHz ?? 0) : null,
            skipped = actual.Sum(x => x.Skipped), maxLatenessUs = actual.Max(x => x.MaxLatenessUs),
            pulses = actual.Sum(x => x.Pulses), held = device.Held.Count, actions = actual
        };
    }

    private static async Task Until(Func<bool> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!done())
            await Task.Delay(8, timeout.Token);
    }

    private sealed class ModelClock : ISessionClock
    {
        public long NowUs { get; private set; }
        public void WaitUntil(long deadlineUs, CancellationToken token) => NowUs = deadlineUs;
        public void Dispose() { }
    }

    private sealed class MeasuredDevice(nint window = 0) : IInputOutput, ISessionSafety
    {
        private readonly SendInputOutput input = new();
        public bool Native => window != 0;
        public bool Available => !Native || GetForegroundWindow() == window;
        public System.Collections.Concurrent.ConcurrentQueue<int> Starts { get; } = new();
        public List<(int Key, long At)> Down { get; } = [];
        public List<int> Up { get; } = [];
        public HashSet<int> Held { get; } = [];

        public void Verify()
        {
            if (!Available) throw new InvalidOperationException("La sonda perdió el foco. Se detuvo la prueba.");
        }

        public void Press(InputBinding binding)
        {
            Verify();
            if (binding.Kind != InputKind.Keyboard || !Keys.Contains(binding.Code) || Held.Contains(binding.Code))
                throw new InvalidOperationException("La entrada no pertenece a esta prueba.");
            if (Native) input.Press(binding);
            Held.Add(binding.Code);
            Starts.Enqueue(binding.Code);
        }

        public void Release(InputBinding binding)
        {
            if (!Held.Contains(binding.Code))
                throw new InvalidOperationException("Se intentó liberar una entrada que la sonda no adquirió.");
            if (Native) input.Release(binding);
            Held.Remove(binding.Code);
        }

        public void Scroll(WheelDirection direction) => throw new InvalidOperationException("La sonda usa exclusivamente el teclado.");

        public void Received(int key, bool down)
        {
            if (down) Down.Add((key, Stopwatch.GetTimestamp()));
            else Up.Add(key);
        }
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
}
