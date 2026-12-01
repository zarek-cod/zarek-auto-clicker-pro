using System;
using System.Globalization;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Windows.Input.Hotkeys;

namespace Zarek.AutoClicker.Desktop.ViewModels.Autoclicker;

public sealed class AutoclickerViewModel : Observable
{
    private readonly SessionController session;
    private readonly Action<AutomationOptions> save;
    private AutomationOptions options;
    private string x = "", y = "", count = "";
    private string? error;
    private readonly CaptureFeedback[] feedback = new CaptureFeedback[3];

    internal AutoclickerViewModel(SessionController session, AutomationOptions options, Action<AutomationOptions> save)
    {
        this.session = session;
        this.options = options;
        this.save = save;
        CaptureOutput = new(() => session.BeginCapture(CaptureTarget.Output), () => Editable);
        CaptureStart = new(() => session.BeginCapture(CaptureTarget.Start), () => Editable);
        CaptureStop = new(() => session.BeginCapture(CaptureTarget.Stop), () => Editable);
        Pick = new(() => session.BeginCapture(CaptureTarget.Position), () => Editable && Fixed);
        session.Captured += OnCaptured;
        session.CaptureChanged += Feedback;
        session.PositionCaptured += point =>
        {
            x = point.X.ToString(CultureInfo.InvariantCulture);
            y = point.Y.ToString(CultureInfo.InvariantCulture);
            Notify(nameof(X));
            Notify(nameof(Y));
            Changed();
        };
        session.StateChanged += RefreshControls;
        session.ReadOptions = Read;
        session.ReadSingleError = () => Error;
        session.SingleConfiguration = () => this.options;
        session.ReadBindings = () => (this.options.Start, this.options.Stop);
        Set(options);
    }

    public TimeValue Interval { get; private set; } = null!;
    public TimeValue Hold { get; private set; } = null!;
    public TimeValue Delay { get; private set; } = null!;
    public TimeValue Limit { get; private set; } = null!;
    public Command CaptureOutput { get; }
    public Command CaptureStart { get; }
    public Command CaptureStop { get; }
    public Command Pick { get; }
    public bool Editable => !session.Busy && !session.Armed;
    public bool Mouse => options.Output.IsPointer;
    public bool MouseButtons => options.Output.Kind == InputKind.Mouse;
    public bool ShowCursorLock => MouseButtons || Lock;
    public bool HasHold => !options.Output.IsDiscrete;
    public bool CanHoldShortcut => !options.Start.IsDiscrete;
    public bool StartMouse => options.Start.IsPointer;
    public bool StopMouse => options.Stop.IsPointer;
    public string OutputLabel => HotkeyRegistration.Describe(options.Output);
    public string StartLabel => HotkeyRegistration.Describe(options.Start);
    public string StopLabel => HotkeyRegistration.Describe(options.Stop);
    public string EmergencyLabel => HotkeyRegistration.Describe(InputBinding.Emergency);
    public bool CapturingOutput => session.Capture == CaptureTarget.Output;
    public bool CapturingStart => session.Capture == CaptureTarget.Start;
    public bool CapturingStop => session.Capture == CaptureTarget.Stop;
    public CaptureFeedback OutputFeedback => feedback[(int)CaptureTarget.Output];
    public CaptureFeedback StartFeedback => feedback[(int)CaptureTarget.Start];
    public CaptureFeedback StopFeedback => feedback[(int)CaptureTarget.Stop];
    public string X { get => x; set { if (x != value) { x = value; Notify(); Changed(); } } }
    public string Y { get => y; set { if (y != value) { y = value; Notify(); Changed(); } } }
    public string Count { get => count; set { if (count != value) { count = value; Notify(); Changed(); } } }
    public bool Single { get => !options.DoubleClick; set { if (value) Apply(options with { DoubleClick = false }); } }
    public bool Double { get => options.DoubleClick; set { if (value) Apply(options with { DoubleClick = true }); } }
    public bool Lock { get => options.LockCursor; set => Apply(options with { LockCursor = value }); }
    public bool Follow { get => !Fixed; set { if (value) Apply(options with { Position = PositionMode.Current, LockCursor = false }); } }
    public bool Fixed { get => options.Position == PositionMode.Fixed; set { if (value) Apply(options with { Position = PositionMode.Fixed }); } }
    public bool Continuous { get => options.Repeat == RepeatMode.Continuous; set { if (value) Repeat(RepeatMode.Continuous); } }
    public bool Limited { get => options.Repeat == RepeatMode.Count; set { if (value) Repeat(RepeatMode.Count); } }
    public bool WhilePressed { get => options.Repeat == RepeatMode.WhilePressed; set { if (value) Repeat(RepeatMode.WhilePressed); } }
    public string? Error => error;
    public bool HasError => error is not null;
    public double ConfiguredHz => Interval.TryGet(out var interval) && interval >= AutomationRules.MinimumIntervalUs
        ? 1_000_000d / interval : 0;
    public string TargetHz => ConfiguredHz > 0 ? $"{ConfiguredHz:0.00} Hz" : "—";

    internal void Set(AutomationOptions value)
    {
        options = value;
        Array.Clear(feedback);
        x = value.Point.X.ToString(CultureInfo.InvariantCulture);
        y = value.Point.Y.ToString(CultureInfo.InvariantCulture);
        count = value.Count.ToString(CultureInfo.InvariantCulture);
        Interval = new(value.IntervalUs, Changed);
        Hold = new(value.HoldUs, Changed);
        Delay = new(value.DelayUs, Changed);
        Limit = new(value.LimitUs, Changed);
        Read();
        Notify(string.Empty);
    }

    private void Repeat(RepeatMode mode) => Apply(options with { Repeat = mode });
    private void Apply(AutomationOptions value)
    {
        if (options == value)
            return;
        options = value;
        Notify(string.Empty);
        Pick.Refresh();
        Changed();
    }

    private AutomationOptions? Read()
    {
        var result = Build(out var message);
        if (error != message)
        {
            error = message;
            Notify(nameof(Error));
            Notify(nameof(HasError));
        }
        return result;
    }

    private AutomationOptions? Build(out string? message)
    {
        message = "Usa enteros en los campos de tiempo. Los minutos y segundos admiten 0–59, los ms y µs 0–999.";
        var hold = options.HoldUs;
        if (!Interval.TryGet(out var interval) || HasHold && !Hold.TryGet(out hold) ||
            !Delay.TryGet(out var delay) || !Limit.TryGet(out var limit))
            return null;

        var point = options.Point;
        if (Mouse && Fixed)
        {
            if (!int.TryParse(x, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var px) ||
                !int.TryParse(y, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var py))
            {
                message = "Escribe coordenadas X e Y enteras.";
                return null;
            }
            point = new(px, py);
            if (!session.Contains(point))
            {
                message = "El punto debe estar dentro de un monitor activo.";
                return null;
            }
        }

        var repetitions = options.Count;
        if (Limited && !int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out repetitions))
        {
            message = "Indica una cantidad de repeticiones válida.";
            return null;
        }

        var result = options with { IntervalUs = interval, HoldUs = hold, DelayUs = delay, LimitUs = limit,
            Point = point, Count = repetitions };
        message = AutomationRules.Validate(result, HotkeyRegistration.DoubleClickWindowUs);
        return message is null ? result : null;
    }

    private void Changed()
    {
        Notify(nameof(TargetHz));
        if (Read() is { } valid)
        {
            options = valid;
            save(valid);
        }
    }

    internal void OnCaptured(CaptureTarget target, InputBinding value)
    {
        var candidate = target switch
        {
            CaptureTarget.Output => options with { Output = value },
            CaptureTarget.Start => options with { Start = value },
            CaptureTarget.Stop => options with { Stop = value },
            _ => options
        };
        var conflict = session.ValidateSingleBindings(candidate) ??
            (target is CaptureTarget.Start or CaptureTarget.Stop ? session.ProbeShortcut(value) : null);
        if (conflict is not null)
        {
            Feedback(target, CaptureFeedback.Conflict);
            CaptureMessage?.Invoke(conflict);
            return;
        }
        Apply(candidate);
    }

    internal event Action<string>? CaptureMessage;

    private void Feedback(CaptureTarget target, CaptureFeedback state)
    {
        if (target == CaptureTarget.Position)
            return;
        feedback[(int)target] = state;
        Notify(target switch
        {
            CaptureTarget.Output => nameof(OutputFeedback),
            CaptureTarget.Start => nameof(StartFeedback),
            _ => nameof(StopFeedback)
        });
    }

    private void RefreshControls()
    {
        Notify(nameof(Editable));
        Notify(nameof(CapturingOutput));
        Notify(nameof(CapturingStart));
        Notify(nameof(CapturingStop));
        CaptureOutput.Refresh();
        CaptureStart.Refresh();
        CaptureStop.Refresh();
        Pick.Refresh();
    }
}
