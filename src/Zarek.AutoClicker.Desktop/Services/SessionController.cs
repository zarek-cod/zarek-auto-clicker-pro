using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Core.Validation.MultiAction;
using Zarek.AutoClicker.Engine.Autoclicker;
using Zarek.AutoClicker.Engine.MultiAction;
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
    private readonly MultiActionEngine multi;
    private readonly MultiActionShortcuts multiKeys = new();
    private CaptureTarget? capture;
    private CaptureSelection? selection;
    private SelectionMode selectionMode;
    private Action<SelectionResult>? captureResult;
    private Action<CaptureFeedback>? captureFeedback;
    private InputBinding? swallowed;
    private InputBinding? heldStart;
    private InputBinding? singleOutput;
    private long swallowedSince;
    private EmergencyMonitor? emergency;
    private bool blocked, active, armed, started, multiStarted, lastWasMulti, disposed, autoRequested, autoSuspended, visible = true;
    private EngineSnapshot last = new(EngineState.Idle);
    private MultiActionSnapshot lastMulti = MultiActionSnapshot.Empty;

    public SessionController(HwndSource source, IInputOutput? output = null)
    {
        this.source = source;
        dispatcher = source.Dispatcher;
        hotkeys = new(source.Handle);
        safety = new(() => Volatile.Read(ref emergency)?.Available == true);
        var transport = output ?? new SendInputOutput();
        engine = new(() => new WaitableSessionClock(), transport, cursor);
        var window = source.Handle;
        multi = new(() => new WaitableSessionClock(), transport, cursor, point => !WindowsCursor.IsOverWindow(window, point));
        input.Received = Receive;
        input.Track = key => Capturing || swallowed is { } pending && pending.SameControl(key) ||
            ReadBindings?.Invoke() is { } keys && (keys.Start.SameControl(key) || keys.Stop.SameControl(key)) ||
            multiKeys.Tracks(key) || multiStarted && multi.Tracks(key) ||
            started && singleOutput is { } bindingOutput && bindingOutput.SameControl(key);
        input.Failed = () => Post(() => Disarm(StopReason.Safety));
        source.AddHook(WindowMessage);
        timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => Update();
    }

    public event Action? StateChanged;
    public event Action? StatisticsChanged;
    public event Action? MultiStatisticsChanged;
    public event Action<Guid, string?, bool>? MultiStartFeedback;
    public event Action<string?>? Notice;
    public event Action<CaptureTarget, InputBinding>? Captured;
    public event Action<ScreenPoint>? PositionCaptured;
    public event Action<CaptureTarget, CaptureFeedback>? CaptureChanged;
    public Func<AutomationOptions?>? ReadOptions { get; set; }
    public Func<string?>? ReadSingleError { get; set; }
    public Func<(InputBinding Start, InputBinding Stop)>? ReadBindings { get; set; }
    public Func<AutomationOptions>? SingleConfiguration { get; set; }
    public Func<Guid, string?>? ReadMultiError { get; set; }
    public Func<PhysicalEvent, string?>? ShortcutStartBlock { get; set; }
    public InputBinding PositionShortcut { get; set; } = InputBinding.Key(0x0D);
    private MultiActionProfile profile = MultiActionProfile.Empty;
    public MultiActionSnapshot MultiSnapshot => multi.Snapshot;
    public EngineSnapshot Snapshot
    {
        get
        {
            if (!lastWasMulti)
                return engine.Snapshot;
            var stats = multi.Snapshot;
            var running = stats.Actions.Where(action => action.Active).ToArray();
            return new(stats.State, stats.Actions.Sum(action => action.Completed), stats.Actions.Sum(action => action.Pulses),
                (running.Length > 0 ? running : stats.Actions).Sum(action => action.MeasuredHz),
                stats.Elapsed, stats.Reason, stats.Error, running.Sum(action => action.TargetHz),
                EventsSent: stats.Actions.Sum(action => action.EventsSent));
        }
    }
    public bool Armed => armed;
    public bool Foreground => active;
    public bool AutoListening => autoRequested && !autoSuspended;
    public bool AutoSuspended => autoRequested && autoSuspended;
    public bool Listening => input.Listening && (active || armed || AutoListening || Busy) && !blocked;
    public bool Busy => started || multiStarted;
    public bool SingleBusy => started;
    public bool MultiBusy => multiStarted;
    public bool MultiActive(Guid id) => multi.IsActive(id);
    public bool Capturing => selection is not null;
    public bool Picking => Capturing && selectionMode == SelectionMode.Point;
    public CaptureTarget? Capture => capture;
    public bool Contains(ScreenPoint point) => cursor.Contains(point);
    public string PickerInstructions(string instruction)
    {
        var hint = $"{instruction} También puedes usar {HotkeyRegistration.Describe(PositionShortcut)}.";
        try
        {
            var region = cursor.Region;
            return region.Restricted
                ? $"{hint} Windows limita el cursor a X {region.Left}–{region.Right - 1}, Y {region.Top}–{region.Bottom - 1}."
                : hint;
        }
        catch (InvalidOperationException) { return hint; }
    }
    public void SetVisible(bool value)
    {
        visible = value;
        if (!value)
            CancelCapture();
        if (value)
        {
            StatisticsChanged?.Invoke();
            MultiStatisticsChanged?.Invoke();
        }
    }

    public void SetActive(bool value)
    {
        active = value;
        if (!value && !Picking)
            CancelCapture();
        RefreshHook();
        StateChanged?.Invoke();
    }

    public string? ValidateSingleBindings(AutomationOptions options) => AutomationRules.ValidateBindings(options) ??
        MultiActionRules.Validate(profile, options, HotkeyRegistration.DoubleClickWindowUs);

    private int? lastWindowsCode;
    public int? LastWindowsCode => lastWindowsCode;
    public bool EmergencyReady => emergency?.Available == true;
    public MultiActionProfile MultiConfiguration => profile;
    public string? InspectShortcut(InputBinding binding) => hotkeys.Inspect(binding).Error;
    public string? ProbeShortcut(InputBinding binding)
    {
        var result = hotkeys.Inspect(binding);
        if (result.WindowsCode is { } code)
        {
            lastWindowsCode = code;
            TechnicalError?.Invoke("Comprobación de atajo", code);
        }
        return result.Error;
    }

    public CursorRegion ReadCursorRegion() => cursor.Region;
    public ScreenPoint ReadCursorPosition() => cursor.Position;
    public event Action<string, int?>? TechnicalError;

    public string? CheckMulti(MultiActionProfile value, bool native)
    {
        var error = MultiActionRules.Validate(value, SingleConfiguration?.Invoke(), HotkeyRegistration.DoubleClickWindowUs);
        if (error is not null || !native)
            return error;
        foreach (var binding in MultiActionRules.Shortcuts(value))
            if (ProbeShortcut(binding) is { } conflict)
                return conflict;
        return null;
    }

    public void SetMultiProfile(MultiActionProfile value)
    {
        profile = value;
        multiKeys.Configure(value);
    }

    private string? EnsureEmergency()
    {
        if (blocked || !hotkeys.SessionNotifications || !WindowsCursor.InputDesktopAccessible())
            return "Windows no confirmó que el escritorio interactivo esté disponible.";
        if (!input.Start())
            return "Windows no permitió observar las entradas físicas.";
        if (emergency?.Available == true)
            return null;
        ReleaseEmergency();
        var registration = EmergencyMonitor.Open(SignalEmergency);
        Volatile.Write(ref emergency, registration.Monitor);
        if (registration.Error is not null)
        {
            if (registration.WindowsCode is { } code) lastWindowsCode = code;
            TechnicalError?.Invoke("Reserva de emergencia", registration.WindowsCode);
        }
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
        if (EnsureEmergency() is { } error)
        {
            Notice?.Invoke(error);
            return;
        }
        if (automatic)
            autoSuspended = false;
        else
            armed = true;
        // Un atajo ocupado no impide escuchar los de las demás acciones. Se vuelve a comprobar al usarlo.
        var conflict = SingleConfiguration?.Invoke() is { } options
            ? ValidateSingleBindings(options) ?? ProbeShortcut(options.Start) ?? ProbeShortcut(options.Stop)
            : null;
        Notice?.Invoke(conflict ?? CheckMulti(profile, native: true));
    }

    public void StartFromButton()
    {
        var options = ReadOptions?.Invoke();
        if (options?.Repeat == RepeatMode.WhilePressed)
        {
            Notice?.Invoke($"Mantén pulsado {HotkeyRegistration.Describe(options.Start)} para iniciar este modo.");
            return;
        }
        if (options is null)
        {
            Notice?.Invoke(ReadSingleError?.Invoke() ?? "Configura la entrada del Autoclicker antes de iniciar.");
            return;
        }
        Start(options, null);
    }

    public void Stop(StopReason reason = StopReason.Requested)
    {
        _ = engine.Stop(reason);
        _ = multi.Stop(reason);
    }

    public void StopMultiAction(Guid id) => multi.StopAction(id);
    public void StopAllMulti() => _ = multi.Stop();

    public void StartAllMulti() => StartAllMulti(null);

    private void StartAllMulti(InputBinding? shortcut)
    {
        var ids = profile.Actions.Where(action => action.Enabled && action.Repeat != RepeatMode.WhilePressed)
            .Select(action => action.Id).ToArray();
        if (ids.Length == 0)
        {
            Notice?.Invoke("Habilita y asigna una acción. Las acciones de tipo Mantener se inician con su atajo individual.");
            return;
        }
        StartMulti(ids, shortcut);
    }

    public void StartMultiAction(Guid id)
    {
        var action = profile.Actions.FirstOrDefault(item => item.Id == id);
        if (action is null)
            return;
        if (action.Repeat == RepeatMode.WhilePressed)
        {
            ReportMultiStart([id], $"Mantén pulsado {HotkeyRegistration.Describe(action.Start!.Value)} para iniciar {action.Name}.");
            return;
        }
        StartMulti([id]);
    }

    private void ReportMultiStart(Guid[] ids, string message, bool shortcut = false)
    {
        foreach (var id in ids.Where(id => !multi.IsActive(id)))
            MultiStartFeedback?.Invoke(id, message, shortcut);
        Notice?.Invoke(message);
    }

    private bool StartMulti(Guid[] ids, InputBinding? shortcut = null)
    {
        if (disposed)
            return false;
        if (started || Capturing)
        {
            ReportMultiStart(ids, started ? "Detén el Autoclicker antes de iniciar Multiacción." : "Termina la captura de entrada antes de iniciar.");
            return false;
        }
        foreach (var id in ids)
        {
            if (ReadMultiError?.Invoke(id) is not { } draftError)
                continue;
            var name = profile.Actions.FirstOrDefault(action => action.Id == id)?.Name;
            ReportMultiStart([id], $"{name}. {draftError}");
            return false;
        }
        if (shortcut is { } binding && ProbeShortcut(binding) is { } unavailable)
        {
            ReportMultiStart(ids, unavailable, shortcut: true);
            return false;
        }
        var error = EnsureEmergency();
        if (error is null)
        {
            if (!multiStarted) safety.Enable();
            error = multi.Start(profile, ids, safety, HotkeyRegistration.DoubleClickWindowUs, SingleConfiguration?.Invoke());
        }
        if (error is null)
        {
            lastWasMulti = multiStarted = true;
            foreach (var id in ids)
                MultiStartFeedback?.Invoke(id, null, false);
            Notice?.Invoke(null);
        }
        else
            ReportMultiStart(ids, error);
        RefreshHook();
        StateChanged?.Invoke();
        return error is null;
    }

    private void Start(AutomationOptions options, InputBinding? hold)
    {
        if (Busy || Capturing || disposed)
            return;
        var error = EnsureEmergency();
        if (error is null)
        {
            safety.Enable();
            if (engine.Start(options, safety, HotkeyRegistration.DoubleClickWindowUs))
            {
                started = true;
                lastWasMulti = false;
                singleOutput = options.Output;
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
        BeginCapture(target switch
        {
            CaptureTarget.Position => SelectionMode.Point,
            CaptureTarget.Output => SelectionMode.Control,
            _ => SelectionMode.Shortcut
        }, result =>
        {
            if (target == CaptureTarget.Position)
                PositionCaptured?.Invoke(result.Point);
            else
                Captured?.Invoke(target, result.Input);
        }, feedback => CaptureChanged?.Invoke(target, feedback), target);
    }

    public void BeginCapture(SelectionMode mode, Action<SelectionResult> result,
        Action<CaptureFeedback> feedback, CaptureTarget? target = null)
    {
        if (!active || started || disposed || Armed && !multiStarted)
            return;
        if (mode == SelectionMode.Point && Busy)
        {
            Notice?.Invoke("Detén la sesión antes de elegir una posición en pantalla.");
            return;
        }
        if (!input.Start())
        {
            feedback(CaptureFeedback.Conflict);
            Notice?.Invoke("Windows no permitió iniciar la captura física.");
            return;
        }
        CancelCapture();
        // Button ejecuta el comando después de soltar el gesto de activación.
        capture = target;
        selectionMode = mode;
        captureResult = result;
        captureFeedback = feedback;
        selection = mode == SelectionMode.Point
            ? new(mode, TimeProvider.System, PositionShortcut, () => cursor.Position,
                point => cursor.Contains(point) && cursor.Region.Contains(point))
            : new(mode, TimeProvider.System);
        feedback(CaptureFeedback.Listening);
        Notice?.Invoke(null);
        RefreshHook();
        StateChanged?.Invoke();
    }

    public void CancelCapture(string? notice = null, CaptureFeedback feedback = CaptureFeedback.Cancelled)
    {
        if (selection is null)
            return;
        var signal = captureFeedback;
        capture = null;
        selection = null;
        captureResult = null;
        captureFeedback = null;
        signal?.Invoke(feedback);
        if (notice is not null)
            Notice?.Invoke(notice);
        RefreshHook();
        StateChanged?.Invoke();
    }

    private bool Receive(PhysicalEvent value)
    {
        if (value.Injected)
            return false;

        if (value.Down && !value.Repeated)
        {
            if (multiStarted && multi.PhysicalDown(value.Control,
                value.Control.IsPointer && WindowsCursor.IsOverWindow(source.Handle, value.Point)))
                return false;
            if (started && singleOutput is { } output && output.SameControl(value.Control))
            {
                engine.StopForPhysicalInput();
                return false;
            }
        }

        if (swallowed is { } ignored && ignored.SameControl(value.Control))
        {
            if (!value.Down)
                swallowed = null;
            return true;
        }

        multiKeys.Release(value, StopMultiAction);
        if (heldStart is { } hold && (!value.Down && hold.SameControl(value.Control) ||
            value.Control.IsModifier && hold.Modifiers != value.Modifiers))
        {
            heldStart = null;
            Stop();
        }

        var multiGesture = Listening ? multiKeys.Find(value) : null;
        if (multiStarted && multiGesture is { Starts: false } stopMulti)
        {
            if (stopMulti.ActionId is { } id)
            {
                if (multi.IsActive(id))
                {
                    StopMultiAction(id);
                    return false;
                }
            }
            else
            {
                StopAllMulti();
                return false;
            }
        }
        if (Capturing)
            return CaptureInput(value);

        if (multiGesture is { Starts: true } startMulti)
        {
            Post(() => RouteMultiStart(startMulti, value));
            return false;
        }

        if (!value.Down || value.Repeated || !Listening || ReadBindings?.Invoke() is not { } bindings)
            return false;
        var stop = Matches(bindings.Stop, value);
        if (!stop && !Matches(bindings.Start, value))
            return false;
        // Las pulsaciones de terceros pasan sin modificar. Solo se evalúan las asignaciones.
        Post(() =>
        {
            if (disposed || Capturing || !Listening)
                return;
            if (stop)
                _ = engine.Stop();
            else
                RouteSingleStart(value);
        });
        return false;
    }

    private void RouteSingleStart(PhysicalEvent value)
    {
        if (ReadBindings?.Invoke() is not { } bindings || !Matches(bindings.Start, value))
            return;
        if (Busy)
        {
            Notice?.Invoke("Detén la sesión actual antes de iniciar el Autoclicker.");
            return;
        }
        if ((ShortcutStartBlock?.Invoke(value) ?? ProbeShortcut(bindings.Start)) is { } blockedBy)
        {
            Notice?.Invoke(blockedBy);
            return;
        }
        if (ReadOptions?.Invoke() is not { } options)
        {
            Notice?.Invoke(ReadSingleError?.Invoke() ?? "Configura el Autoclicker antes de iniciar.");
            return;
        }
        if (options.Repeat == RepeatMode.WhilePressed && !input.IsDown(value.Control))
        {
            Notice?.Invoke($"Mantén pulsado {HotkeyRegistration.Describe(options.Start)} para iniciar este modo.");
            return;
        }
        Start(options, options.Repeat == RepeatMode.WhilePressed ? options.Start : null);
    }

    private void RouteMultiStart(MultiActionShortcuts.Gesture gesture, PhysicalEvent value)
    {
        if (disposed || Capturing || !Listening || multiKeys.Find(value) != gesture)
            return;
        if (ShortcutStartBlock?.Invoke(value) is { } blockedBy)
        {
            if (gesture.ActionId is { } actionId) ReportMultiStart([actionId], blockedBy);
            else Notice?.Invoke(blockedBy);
            return;
        }
        if (gesture.ActionId is not { } id)
        {
            StartAllMulti(gesture.Binding);
            return;
        }
        var definition = profile.Actions.FirstOrDefault(action => action.Id == id);
        if (definition is null)
            return;
        var holding = definition.Repeat == RepeatMode.WhilePressed;
        if (holding && !input.IsDown(value.Control))
        {
            ReportMultiStart([id], $"Mantén pulsado {HotkeyRegistration.Describe(gesture.Binding)} para iniciar {definition.Name}.");
            return;
        }
        if (StartMulti([id], gesture.Binding) && holding)
            multiKeys.Hold(id, gesture.Binding);
    }

    private bool CaptureInput(PhysicalEvent value)
    {
        var current = selection;
        var result = current?.Observe(value) ?? default;
        if (result.Status == SelectionStatus.Pending)
            return false;
        if (result.Swallow && !value.Control.IsDiscrete)
            Swallow(value.Control);
        Post(() =>
        {
            if (!ReferenceEquals(selection, current) || blocked || !visible || (!active && !Picking))
                return;
            if (result.Status == SelectionStatus.Unreachable)
            {
                Notice?.Invoke("El punto no pertenece a un monitor activo o queda fuera de la región permitida del cursor.");
                return;
            }
            var accept = captureResult;
            var cancelled = result.Status == SelectionStatus.Cancelled;
            CancelCapture(cancelled ? "Captura cancelada." : null,
                cancelled ? CaptureFeedback.Cancelled : CaptureFeedback.Assigned);
            if (!cancelled)
                accept?.Invoke(result);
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

        if (Busy && (emergency?.Available != true || !input.Listening || !WindowsCursor.InputDesktopAccessible()))
            Disarm(StopReason.Safety);
        else if (Busy)
            safety.Beat();

        var snapshot = engine.Snapshot;
        var ended = started && snapshot.State is EngineState.Idle or EngineState.Faulted;
        if (ended)
        {
            started = false;
            heldStart = null;
            singleOutput = null;
            safety.Invalidate();
            if (snapshot.Error is not null)
            {
                armed = false;
                autoSuspended = autoRequested;
                Notice?.Invoke(snapshot.Error);
            }
            RefreshHook();
        }
        var endedMulti = multiStarted && !multi.Busy;
        var board = multi.Snapshot;
        if (endedMulti)
        {
            multiStarted = false;
            multiKeys.Clear();
            safety.Invalidate();
            if (board.Error is not null)
            {
                armed = false;
                autoSuspended = autoRequested;
                Notice?.Invoke(board.Error);
            }
            RefreshHook();
        }
        if (lastMulti != board || endedMulti)
        {
            foreach (var failed in board.Actions.Where(action => action.Error is not null))
            {
                if (lastMulti.Actions.Any(old => old.Id == failed.Id && old.Error == failed.Error))
                    continue;
                if (failed.WindowsCode is { } code) lastWindowsCode = code;
                TechnicalError?.Invoke(failed.Reason == StopReason.PhysicalConflict
                    ? "Multiacción · Conflicto físico" : "Multiacción · Error de ejecución", failed.WindowsCode);
            }
            var changed = endedMulti || lastMulti.State != board.State;
            lastMulti = board;
            if (changed)
                StateChanged?.Invoke();
            if (visible)
            {
                MultiStatisticsChanged?.Invoke();
                if (lastWasMulti)
                    StatisticsChanged?.Invoke();
            }
        }
        if (last != snapshot)
        {
            if (snapshot.Error is not null && snapshot.Error != last.Error)
            {
                if (snapshot.WindowsCode is { } code) lastWindowsCode = code;
                TechnicalError?.Invoke("Autoclicker · Error de ejecución", snapshot.WindowsCode);
            }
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
        if (Busy)
            Stop(reason);
        if (reason == StopReason.Safety)
            Notice?.Invoke("Se desarmó la automatización por un cambio en el escritorio o en la supervisión.");
        CancelCapture();
        RefreshHook();
        StateChanged?.Invoke();
    }

    private void RefreshHook()
    {
        if (!armed && !AutoListening && !Busy)
            ReleaseEmergency();
        if ((!active || blocked) && !armed && !AutoListening && !Busy && !Capturing && swallowed is null)
            input.Dispose();
        else if (!blocked && (active || armed || AutoListening || Busy || Capturing) && !input.Listening && !input.Start())
            Notice?.Invoke("Windows no permitió activar los atajos físicos.");
        timer.IsEnabled = Busy || Capturing || swallowed is not null;
    }

    private void ReleaseEmergency() => Interlocked.Exchange(ref emergency, null)?.Dispose();

    public Task CloseAsync()
    {
        Disarm();
        return Task.WhenAll(engine.Stop(), multi.Stop());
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
