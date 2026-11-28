using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Engine.Autoclicker;
using Zarek.AutoClicker.Engine.Safety;
using Zarek.AutoClicker.Windows.Cursor;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;
using Zarek.AutoClicker.Windows.Input.Injection;
using Zarek.AutoClicker.Windows.Timing;

namespace Zarek.AutoClicker.Desktop.Services;

internal enum CaptureTarget { Output, Start, Stop, Position }

internal sealed class SessionController : IDisposable
{
    private readonly PhysicalInput input = new();
    private readonly WindowsCursor cursor = new();
    private readonly SessionSafety safety = new();
    private readonly HwndSource source;
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer timer;
    private readonly HotkeyRegistration hotkeys;
    private readonly AutomationEngine engine;
    private CaptureTarget? capture;
    private CaptureSelection? selection;
    private InputBinding? swallowed;
    private InputBinding? heldStart;
    private long swallowedSince;
    private long lastObservedEmergencyKey;
    private bool blocked, active, armed, started, disposed;
    private EngineSnapshot last = new(EngineState.Idle);

    public SessionController(HwndSource source)
    {
        this.source = source;
        dispatcher = source.Dispatcher;
        hotkeys = new(source.Handle);
        engine = new(() => new WaitableSessionClock(), new SendInputOutput(), cursor);
        input.Received = Receive;
        input.Failed = () => Post(() => Disarm(StopReason.Safety));
        source.AddHook(WindowMessage);
        timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => Update();
    }

    public event Action? StateChanged;
    public event Action<string?>? Notice;
    public event Action<CaptureTarget, InputBinding>? Captured;
    public event Action<ScreenPoint>? PositionCaptured;
    public Func<AutomationOptions?>? ReadOptions { get; set; }
    public Func<(InputBinding Start, InputBinding Stop)>? ReadBindings { get; set; }
    public Func<bool>? EditingText { get; set; }
    public EngineSnapshot Snapshot => engine.Snapshot;
    public bool Armed => armed;
    public bool Busy => started;
    public CaptureTarget? Capture => capture;
    public bool Contains(ScreenPoint point) => cursor.Contains(point);

    public void SetActive(bool value)
    {
        active = value;
        if (!value)
            CancelCapture();
        RefreshHook();
    }

    public string? CheckShortcuts(AutomationOptions options, bool checkEmergency = true) =>
        AutomationRules.ValidateBindings(options) ?? hotkeys.Probe(options.Start) ?? hotkeys.Probe(options.Stop) ??
        (checkEmergency ? hotkeys.Probe(InputBinding.Emergency) : null);

    private string? Prepare(AutomationOptions options)
    {
        if (blocked || !hotkeys.SessionNotifications || !WindowsCursor.InputDesktopAccessible())
            return "Windows no confirmó que el escritorio interactivo esté disponible.";
        var error = CheckShortcuts(options, checkEmergency: false);
        if (error is not null)
            return error;
        if (!input.Start())
            return "Windows no permitió observar las entradas físicas.";
        return hotkeys.ReserveEmergency();
    }

    public void ToggleArmed()
    {
        if (armed)
        {
            Disarm();
            return;
        }

        var options = ReadOptions?.Invoke();
        if (options is null)
            return;
        var error = Prepare(options);
        if (error is null)
        {
            armed = true;
            Notice?.Invoke(null);
        }
        else
            Notice?.Invoke(error);
        RefreshHook();
        StateChanged?.Invoke();
    }

    public void StartFromButton()
    {
        var options = ReadOptions?.Invoke();
        if (options?.Repeat == RepeatMode.WhilePressed)
        {
            Notice?.Invoke($"Mantén pulsado {HotkeyRegistration.Describe(options.Start)} para iniciar este modo.");
            return;
        }
        if (options is not null)
            Start(options, null);
    }

    public void Stop(StopReason reason = StopReason.Requested) => _ = engine.Stop(reason);

    private void Start(AutomationOptions options, InputBinding? hold)
    {
        if (started || capture is not null || disposed)
            return;
        var error = Prepare(options);
        if (error is null)
        {
            safety.Enable();
            if (engine.Start(options, safety, HotkeyRegistration.DoubleClickWindowUs))
            {
                started = true;
                heldStart = hold;
                Notice?.Invoke(null);
            }
            else
                error = engine.Snapshot.Error;
        }
        if (error is not null)
            Notice?.Invoke(error);
        RefreshHook();
        StateChanged?.Invoke();
    }

    public void BeginCapture(CaptureTarget target)
    {
        if (Busy || Armed || !active)
            return;
        if (capture == target)
        {
            CancelCapture();
            return;
        }
        if (!input.Start())
        {
            Notice?.Invoke("Windows no permitió iniciar la captura física.");
            return;
        }

        // El botón WPF ejecuta su comando después de soltar el gesto de activación.
        capture = target;
        selection = new(target switch
        {
            CaptureTarget.Position => SelectionMode.Point,
            CaptureTarget.Output => SelectionMode.Control,
            _ => SelectionMode.Shortcut
        }, TimeProvider.System);
        Notice?.Invoke(null);
        RefreshHook();
        StateChanged?.Invoke();
    }

    public void CancelCapture(string? notice = null)
    {
        if (capture is null)
            return;
        capture = null;
        selection = null;
        if (notice is not null)
            Notice?.Invoke(notice);
        RefreshHook();
        StateChanged?.Invoke();
    }

    private bool Receive(PhysicalEvent value)
    {
        if (value.Down && value.Control.SameControl(InputBinding.Emergency))
            lastObservedEmergencyKey = Stopwatch.GetTimestamp();
        if (value.Injected)
            return false;

        if (swallowed is { } ignored && ignored.SameControl(value.Control))
        {
            if (!value.Down)
                swallowed = null;
            return true;
        }

        if (value.Down && !value.Repeated && Matches(InputBinding.Emergency, value))
        {
            Post(() => Disarm(StopReason.Emergency));
            return false;
        }

        if (capture is { } target)
            return CaptureInput(target, value);

        if (heldStart is { } hold && (!value.Down && hold.SameControl(value.Control) ||
            value.Control.IsModifier && hold.Modifiers != value.Modifiers))
        {
            heldStart = null;
            Stop();
        }

        if (!value.Down || value.Repeated || !active && !armed && !started || ReadBindings?.Invoke() is not { } bindings)
            return false;
        var stop = Matches(bindings.Stop, value);
        if (!stop && (started || !Matches(bindings.Start, value)))
            return false;
        // Las pulsaciones de terceros pasan sin modificar. Solo se evalúan las asignaciones.
        Post(() =>
        {
            if (disposed || capture is not null || !active && !armed && !started)
                return;
            if (stop)
                Stop();
            else if (!started && !(active && EditingText?.Invoke() == true) &&
                ReadOptions?.Invoke() is { } options && Matches(options.Start, value) &&
                (options.Repeat != RepeatMode.WhilePressed || input.IsDown(value.Control)))
                Start(options, options.Repeat == RepeatMode.WhilePressed ? options.Start : null);
        });
        return false;
    }

    private bool CaptureInput(CaptureTarget target, PhysicalEvent value)
    {
        var current = selection;
        var result = current?.Observe(value) ?? default;
        if (result.Status == SelectionStatus.Pending)
            return false;
        if (result.Swallow)
            Swallow(value.Control);
        Post(() =>
        {
            if (!ReferenceEquals(selection, current) || !active)
                return;
            var cancelled = result.Status == SelectionStatus.Cancelled;
            CancelCapture(cancelled ? "Captura cancelada." : null);
            if (cancelled)
                return;
            if (target == CaptureTarget.Position)
                PositionCaptured?.Invoke(result.Point);
            else
                Captured?.Invoke(target, result.Input);
        });
        return result.Swallow;
    }

    private void Swallow(InputBinding control)
    {
        swallowed = control;
        swallowedSince = Stopwatch.GetTimestamp();
    }

    private static bool Matches(InputBinding binding, PhysicalEvent value) =>
        binding.Modifiers == value.Modifiers && binding.WithoutModifiers().SameControl(value.Control);

    private void Post(Action action) => dispatcher.BeginInvoke(DispatcherPriority.Input, action);

    private nint WindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int sessionChange = 0x02B1;
        if (message == sessionChange && ((int)wParam is 0x1 or 0x3 or 0x5 or 0x8))
            blocked = false;
        if (message == sessionChange && ((int)wParam is 0x2 or 0x4 or 0x6 or 0x7))
            blocked = true;
        if (message == 0x007E || message == 0x0051 || message == 0x0218 && (int)wParam == 4 ||
            message == sessionChange && blocked)
        {
            safety.Invalidate();
            Post(() => Disarm(StopReason.Safety));
        }

        if (message == 0x0312 && (int)wParam == HotkeyRegistration.EmergencyId)
        {
            // La parada física se atiende en el hook. Una notificación sin evento
            // observado indica pérdida de supervisión, no una entrada física validada.
            if (lastObservedEmergencyKey == 0 ||
                Stopwatch.GetElapsedTime(lastObservedEmergencyKey) > TimeSpan.FromSeconds(1))
                Disarm(StopReason.Safety);
            handled = true;
        }
        return 0;
    }

    private void Update()
    {
        if (selection?.Expired == true)
            CancelCapture("La captura agotó sus 10 segundos.");
        if (swallowed is not null && Stopwatch.GetElapsedTime(swallowedSince) > TimeSpan.FromSeconds(2))
            swallowed = null;

        if ((started || armed) && (!hotkeys.EmergencyRegistered || !input.Listening || !WindowsCursor.InputDesktopAccessible()))
            Disarm(StopReason.Safety);
        else if (started)
            safety.Beat();

        var snapshot = engine.Snapshot;
        if (started && snapshot.State is EngineState.Idle or EngineState.Faulted)
        {
            started = false;
            heldStart = null;
            safety.Invalidate();
            if (snapshot.Error is not null)
            {
                armed = false;
                Notice?.Invoke(snapshot.Error);
            }
            RefreshHook();
        }
        if (last != snapshot)
        {
            last = snapshot;
            StateChanged?.Invoke();
        }
        RefreshHook();
    }

    private void Disarm(StopReason reason = StopReason.Requested)
    {
        armed = false;
        if (started)
            Stop(reason);
        if (reason == StopReason.Safety)
            Notice?.Invoke("Se desarmó la automatización por un cambio en el escritorio o en la supervisión.");
        CancelCapture();
        RefreshHook();
        StateChanged?.Invoke();
    }

    private void RefreshHook()
    {
        if (!armed && !started)
            hotkeys.ReleaseEmergency();
        if (!active && !armed && !started && capture is null && swallowed is null)
            input.Dispose();
        else if (active && !input.Listening && !input.Start())
            Notice?.Invoke("Windows no permitió activar los atajos físicos.");
        timer.IsEnabled = armed || started || capture is not null || swallowed is not null;
    }

    public Task CloseAsync()
    {
        Disarm();
        return engine.Stop();
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
        safety.Invalidate();
        source.RemoveHook(WindowMessage);
        input.Dispose();
        hotkeys.Dispose();
    }
}
