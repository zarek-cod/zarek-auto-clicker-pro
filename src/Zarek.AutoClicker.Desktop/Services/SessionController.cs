using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Engine.Autoclicker;
using Zarek.AutoClicker.Engine.Safety;
using Zarek.AutoClicker.Windows.Cursor;
using Zarek.AutoClicker.Windows.Displays;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;
using Zarek.AutoClicker.Windows.Input.Injection;
using Zarek.AutoClicker.Windows.Timing;

namespace Zarek.AutoClicker.Desktop.Services;

internal enum CaptureTarget { Output, Start, Stop, Position }
public enum CaptureFeedback { Idle, Listening, Assigned, Conflict, Cancelled, Expired }

internal sealed class SessionController : IDisposable
{
    private readonly PhysicalInput input = new();
    private readonly WindowsCursor cursor = new();
    private readonly SessionSafety safety;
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
    private EmergencyMonitor? emergency;
    private bool blocked, active, armed, started, disposed, autoRequested, autoSuspended, visible = true;
    private EngineSnapshot last = new(EngineState.Idle);

    public SessionController(HwndSource source, IInputOutput? output = null)
    {
        this.source = source;
        dispatcher = source.Dispatcher;
        hotkeys = new(source.Handle);
        safety = new(() => Volatile.Read(ref emergency)?.Available == true);
        engine = new(() => new WaitableSessionClock(), output ?? new SendInputOutput(), cursor);
        input.Received = Receive;
        input.Track = key => capture is not null || swallowed is { } pending && pending.SameControl(key) ||
            ReadBindings?.Invoke() is { } keys && (keys.Start.SameControl(key) || keys.Stop.SameControl(key));
        input.Failed = () => Post(() => Disarm(StopReason.Safety));
        source.AddHook(WindowMessage);
        timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => Update();
    }

    public event Action? StateChanged;
    public event Action? StatisticsChanged;
    public event Action<string?>? Notice;
    public event Action<CaptureTarget, InputBinding>? Captured;
    public event Action<ScreenPoint>? PositionCaptured;
    public event Action<CaptureTarget, CaptureFeedback>? CaptureChanged;
    public Func<AutomationOptions?>? ReadOptions { get; set; }
    public Func<(InputBinding Start, InputBinding Stop)>? ReadBindings { get; set; }
    public Func<PhysicalEvent, bool>? CanStartShortcut { get; set; }
    public EngineSnapshot Snapshot => engine.Snapshot;
    public bool Armed => armed;
    public bool Foreground => active;
    public bool AutoListening => autoRequested && !autoSuspended;
    public bool AutoSuspended => autoRequested && autoSuspended;
    public bool Listening => input.Listening && (active || armed || AutoListening || started) && !blocked;
    public bool Busy => started;
    public CaptureTarget? Capture => capture;
    public bool Contains(ScreenPoint point) => cursor.Contains(point);
    public void SetVisible(bool value)
    {
        visible = value;
        if (value)
            StatisticsChanged?.Invoke();
    }

    public void SetActive(bool value)
    {
        active = value;
        if (!value)
            CancelCapture();
        RefreshHook();
        StateChanged?.Invoke();
    }

    public string? CheckShortcuts(AutomationOptions options, bool checkEmergency = true) =>
        AutomationRules.ValidateBindings(options) ?? hotkeys.Probe(options.Start) ?? hotkeys.Probe(options.Stop) ??
        (checkEmergency && emergency?.Available != true ? hotkeys.Probe(InputBinding.Emergency) : null);

    private string? Prepare(AutomationOptions options)
    {
        if (blocked || !hotkeys.SessionNotifications || !WindowsCursor.InputDesktopAccessible())
            return "Windows no confirmó que el escritorio interactivo esté disponible.";
        var error = CheckShortcuts(options, checkEmergency: false);
        if (error is not null)
            return error;
        if (!input.Start())
            return "Windows no permitió observar las entradas físicas.";
        if (emergency?.Available == true)
            return null;
        ReleaseEmergency();
        var registration = EmergencyMonitor.Open(SignalEmergency);
        Volatile.Write(ref emergency, registration.Monitor);
        return registration.Error;
    }

    public void SetAutoListening(bool enabled)
    {
        autoRequested = enabled;
        autoSuspended = enabled;
        if (enabled)
            EnableBackground(automatic: true);
        RefreshHook();
        StateChanged?.Invoke();
    }

    public void ToggleArmed()
    {
        if (autoRequested)
        {
            if (autoSuspended)
                EnableBackground(automatic: true);
            else
                Disarm();
            RefreshHook();
            StateChanged?.Invoke();
            return;
        }
        if (armed)
        {
            Disarm();
            return;
        }

        EnableBackground(automatic: false);
        RefreshHook();
        StateChanged?.Invoke();
    }

    private void EnableBackground(bool automatic)
    {
        var options = ReadOptions?.Invoke();
        if (options is null)
            return;
        var error = Prepare(options);
        if (error is null)
        {
            if (automatic)
                autoSuspended = false;
            else
                armed = true;
            Notice?.Invoke(null);
        }
        else
            Notice?.Invoke(error);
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
        CaptureChanged?.Invoke(target, CaptureFeedback.Listening);
        Notice?.Invoke(null);
        RefreshHook();
        StateChanged?.Invoke();
    }

    public void CancelCapture(string? notice = null, CaptureFeedback feedback = CaptureFeedback.Cancelled)
    {
        if (capture is not { } target)
            return;
        capture = null;
        selection = null;
        CaptureChanged?.Invoke(target, feedback);
        if (notice is not null)
            Notice?.Invoke(notice);
        RefreshHook();
        StateChanged?.Invoke();
    }

    private bool Receive(PhysicalEvent value)
    {
        if (value.Injected)
            return false;

        if (swallowed is { } ignored && ignored.SameControl(value.Control))
        {
            if (!value.Down)
                swallowed = null;
            return true;
        }

        if (capture is { } target)
            return CaptureInput(target, value);

        if (heldStart is { } hold && (!value.Down && hold.SameControl(value.Control) ||
            value.Control.IsModifier && hold.Modifiers != value.Modifiers))
        {
            heldStart = null;
            Stop();
        }

        if (!value.Down || value.Repeated || !Listening || ReadBindings?.Invoke() is not { } bindings)
            return false;
        var stop = Matches(bindings.Stop, value);
        if (!stop && (started || !Matches(bindings.Start, value)))
            return false;
        // Las pulsaciones de terceros pasan sin modificar. Solo se evalúan las asignaciones.
        Post(() =>
        {
            if (disposed || capture is not null || !Listening)
                return;
            if (stop)
                Stop();
            else if (!started && CanStartShortcut?.Invoke(value) != false &&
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
        if (result.Swallow && !value.Control.IsDiscrete)
            Swallow(value.Control);
        Post(() =>
        {
            if (!ReferenceEquals(selection, current) || !active)
                return;
            var cancelled = result.Status == SelectionStatus.Cancelled;
            CancelCapture(cancelled ? "Captura cancelada." : null,
                cancelled ? CaptureFeedback.Cancelled : CaptureFeedback.Assigned);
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

    private void Post(Action action)
    {
        if (!dispatcher.HasShutdownStarted)
            dispatcher.BeginInvoke(DispatcherPriority.Input, action);
    }

    private void SignalEmergency(StopReason reason)
    {
        Stop(reason);
        safety.Invalidate();
        Post(() => { if (!disposed) Disarm(reason); });
    }

    private nint WindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (DesktopLifecycle.Interpret(message, (int)wParam))
        {
            case DesktopChange.Available:
                blocked = false;
                Post(() => { RefreshHook(); StateChanged?.Invoke(); });
                break;
            case DesktopChange.Unavailable:
                blocked = true;
                goto case DesktopChange.ConfigurationChanged;
            case DesktopChange.ConfigurationChanged:
                Stop(StopReason.Safety);
                safety.Invalidate();
                Post(() => Disarm(StopReason.Safety));
                break;
        }

        return 0;
    }

    private void Update()
    {
        if (selection?.Expired == true)
            CancelCapture("La captura agotó sus 10 segundos.", CaptureFeedback.Expired);
        if (swallowed is not null && Stopwatch.GetElapsedTime(swallowedSince) > TimeSpan.FromSeconds(2))
            swallowed = null;

        if (started && (emergency?.Available != true || !input.Listening || !WindowsCursor.InputDesktopAccessible()))
            Disarm(StopReason.Safety);
        else if (started)
            safety.Beat();

        var snapshot = engine.Snapshot;
        var ended = started && snapshot.State is EngineState.Idle or EngineState.Faulted;
        if (ended)
        {
            started = false;
            heldStart = null;
            safety.Invalidate();
            if (snapshot.Error is not null)
            {
                armed = false;
                autoSuspended = autoRequested;
                Notice?.Invoke(snapshot.Error);
            }
            RefreshHook();
        }
        if (last != snapshot)
        {
            var stateChanged = ended || last.State != snapshot.State;
            last = snapshot;
            if (stateChanged)
                StateChanged?.Invoke();
            if (stateChanged || visible)
                StatisticsChanged?.Invoke();
        }
        RefreshHook();
    }

    private void Disarm(StopReason reason = StopReason.Requested)
    {
        armed = false;
        autoSuspended = autoRequested;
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
        if (!armed && !AutoListening && !started)
            ReleaseEmergency();
        if ((!active || blocked) && !armed && !AutoListening && !started && capture is null && swallowed is null)
            input.Dispose();
        else if (active && !input.Listening && !input.Start())
            Notice?.Invoke("Windows no permitió activar los atajos físicos.");
        timer.IsEnabled = started || capture is not null || swallowed is not null;
    }

    private void ReleaseEmergency() => Interlocked.Exchange(ref emergency, null)?.Dispose();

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
        ReleaseEmergency();
        input.Dispose();
        hotkeys.Dispose();
    }
}
