using System;
using System.Globalization;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Core.Validation.MultiAction;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.ViewModels.Autoclicker;
using Zarek.AutoClicker.Windows.Input.Capture;

namespace Zarek.AutoClicker.Desktop.ViewModels.MultiAction;

public sealed class ActionCardViewModel : Observable
{
    private readonly MultiActionViewModel board;
    private readonly SessionController session;
    private MultiActionDefinition draft;
    private string name, x, y, count;
    private ActionMetrics? metrics;
    private bool editability, running;
    private int number;
    private string? error, startError;
    private bool shortcutUnavailable;

    internal ActionCardViewModel(MultiActionViewModel board, SessionController session, MultiActionDefinition initial)
    {
        this.board = board;
        this.session = session;
        Stored = draft = initial;
        name = initial.Name;
        x = initial.Point.X.ToString(CultureInfo.InvariantCulture);
        y = initial.Point.Y.ToString(CultureInfo.InvariantCulture);
        count = initial.Count.ToString(CultureInfo.InvariantCulture);
        Interval = new(initial.IntervalUs, Edit);
        Hold = new(initial.HoldUs, Edit);
        Delay = new(initial.DelayUs, Edit);
        Limit = new(initial.LimitUs, Edit);
        ClearLimit = new(() => { Limit = new(0, Edit); Edit(); }, () => CanEdit && Limit.TryGet(out var limit) && limit > 0);
        Output = new(session, SelectionMode.Control, () => draft.Output, input => Assign(draft with { Output = input }),
            () => CanEdit);
        StartShortcut = new(session, SelectionMode.Shortcut, () => draft.Start, input => Assign(draft with { Start = input }),
            () => CanEdit);
        StopShortcut = new(session, SelectionMode.Shortcut, () => draft.Stop, input => Assign(draft with { Stop = input }),
            () => CanEdit);
        Start = new(() => session.StartMultiAction(Id), () => !Running && Enabled && !session.SingleBusy && !session.Capturing);
        Stop = new(() => session.StopMultiAction(Id), () => Running);
        Duplicate = new(() => board.Duplicate(this), () => board.CanAdd);
        Remove = new(() => board.Remove(this), () => CanEdit);
        Up = new(() => board.Move(this, -1), () => number > 1);
        Down = new(() => board.Move(this, 1), () => number < board.Cards.Count);
        Pick = new(() => session.BeginCapture(SelectionMode.Point, result =>
        {
            x = result.Point.X.ToString(CultureInfo.InvariantCulture);
            y = result.Point.Y.ToString(CultureInfo.InvariantCulture);
            Notify(nameof(X));
            Notify(nameof(Y));
            Edit();
        }, _ => { }), () => CanEdit && Fixed && Pointer);
        RefreshControls();
    }

    public Guid Id => Stored.Id;
    internal MultiActionDefinition Stored { get; private set; }
    public TimeValue Interval { get; }
    public TimeValue Hold { get; private set; }
    public TimeValue Delay { get; }
    public TimeValue Limit { get; private set; }
    public Command ClearLimit { get; }
    public BindingSlot Output { get; }
    public BindingSlot StartShortcut { get; }
    public BindingSlot StopShortcut { get; }
    public Command Start { get; }
    public Command Stop { get; }
    public Command Duplicate { get; }
    public Command Remove { get; }
    public Command Up { get; }
    public Command Down { get; }
    public Command Pick { get; }
    public bool CanEdit => editability;
    public bool Running => running;
    public bool Pointer => draft.Output?.IsPointer == true;
    public bool Pressable => draft.Output is { IsDiscrete: false };
    public bool MouseButton => draft.Output?.Kind == InputKind.Mouse;
    public bool ShowCursorLock => MouseButton || Lock;
    public string Number => $"#{number:00}";
    public string Name { get => name; set { if (name != value) { name = value; Edit(); } } }
    public string X { get => x; set { if (x != value) { x = value; Edit(); } } }
    public string Y { get => y; set { if (y != value) { y = value; Edit(); } } }
    public string Count { get => count; set { if (count != value) { count = value; Edit(); } } }
    public bool Enabled { get => draft.Enabled; set => Set(draft with { Enabled = value }); }
    public bool Fixed { get => draft.Position == PositionMode.Fixed; set { if (value) Set(draft with { Position = PositionMode.Fixed }); } }
    public bool Follow { get => !Fixed; set { if (value) Set(draft with { Position = PositionMode.Current, LockCursor = false }); } }
    public bool Lock { get => draft.LockCursor; set => Set(draft with { LockCursor = value }); }
    public bool Single { get => !draft.DoubleClick; set { if (value) Set(draft with { DoubleClick = false }); } }
    public bool Double { get => draft.DoubleClick; set { if (value) Set(draft with { DoubleClick = true }); } }
    public bool Continuous { get => draft.Repeat == RepeatMode.Continuous; set { if (value) Set(draft with { Repeat = RepeatMode.Continuous }); } }
    public bool Limited { get => draft.Repeat == RepeatMode.Count; set { if (value) Set(draft with { Repeat = RepeatMode.Count }); } }
    public bool HoldMode { get => draft.Repeat == RepeatMode.WhilePressed; set { if (value) Set(draft with { Repeat = RepeatMode.WhilePressed }); } }
    public bool HoldModeAvailable => draft.Start is { IsDiscrete: false };
    public string? Error => error ?? startError ?? metrics?.Error;
    public bool HasError => Error is not null;
    internal string? DraftError => error;
    public bool Executing => metrics?.State == ActionPhase.Running;
    public string? WaitingFor => metrics?.WaitingFor;
    public bool HasWaitMessage => WaitingFor is not null;
    public string LimitSummary => !Limit.TryGet(out var limit) ? "Límite inválido" : limit == 0 ? "Sin límite de tiempo" :
        $"Límite configurado: {limit:N0} µs";
    public bool HasConfiguredLimit => Limit.TryGet(out var maximum) && maximum > 0;
    public bool LimitTooShort => Limit.TryGet(out var limit) && limit > 0 && Pressable &&
        Hold.TryGet(out var hold) && limit < (Double && MouseButton ? 2 * hold + AutomationRules.DoubleGapUs : hold);
    public string? StopDetail => metrics is { Reason: StopReason.Limit } result
        ? $"Venció el límite efectivo de {result.LimitUs:N0} µs. Se completaron {result.Completed} acciones." : null;
    public bool HasStopDetail => StopDetail is not null;
    public string Target => draft.Output is not null && Interval.TryGet(out var us) && us > 0 ? $"{1_000_000d / us:0.00} Hz" : "—";
    public string Measured => metrics?.MeasuredHz > 0 ? $"{metrics.MeasuredHz:0.00} Hz" : "—";
    public string Result => $"{metrics?.Completed ?? 0} acciones · {metrics?.Pulses ?? 0} pulsaciones";
    public string Elapsed => metrics is { } item ? $"{(int)item.Elapsed.TotalHours:00}:{item.Elapsed.Minutes:00}:{item.Elapsed.Seconds:00}" : "00:00:00";
    public string Remaining => Limited ? $"{metrics?.Remaining ?? draft.Count} restantes" : string.Empty;
    public string State => metrics switch
    {
        _ when error is not null => "Error de configuración",
        _ when shortcutUnavailable => "Atajo no disponible",
        _ when !Enabled => "Deshabilitada",
        _ when draft.Output is null => "Sin configurar",
        { State: ActionPhase.Waiting } => "Esperando",
        { State: ActionPhase.Running } => "Ejecutando",
        { Reason: StopReason.PhysicalConflict } => "Conflicto físico",
        { State: ActionPhase.Faulted } => "Error de ejecución",
        { Reason: StopReason.Completed } => "Completada",
        { Reason: StopReason.Limit } => "Límite alcanzado",
        { Reason: StopReason.Emergency } => "Parada de emergencia",
        { Reason: StopReason.Safety } => "Parada de seguridad",
        { Reason: StopReason.Requested } => "Detenida",
        _ => "Preparada"
    };

    internal void SetNumber(int value)
    {
        number = value;
        Notify(nameof(Number));
        Up.Refresh();
        Down.Refresh();
    }

    internal void RefreshControls()
    {
        var active = session.MultiActive(Id);
        var editable = !session.SingleBusy && !active && (!session.Armed || session.MultiBusy);
        if (running != active) { running = active; Notify(nameof(Running)); }
        if (editability != editable) { editability = editable; Notify(nameof(CanEdit)); }
        Start.Refresh(); Stop.Refresh(); Duplicate.Refresh(); Remove.Refresh(); Pick.Refresh(); ClearLimit.Refresh();
        Output.Refresh(); StartShortcut.Refresh(); StopShortcut.Refresh();
    }

    internal void UpdateMetrics(ActionMetrics? value)
    {
        if (metrics == value) return;
        var old = metrics;
        metrics = value;
        if (old?.State != value?.State || old?.Reason != value?.Reason || old?.LimitUs != value?.LimitUs)
        { Notify(nameof(State)); Notify(nameof(Executing)); Notify(nameof(StopDetail)); Notify(nameof(HasStopDetail)); }
        if (old?.WaitingFor != value?.WaitingFor) { Notify(nameof(WaitingFor)); Notify(nameof(HasWaitMessage)); }
        if (old?.Error != value?.Error) { Notify(nameof(Error)); Notify(nameof(HasError)); }
        if (old?.MeasuredHz != value?.MeasuredHz) Notify(nameof(Measured));
        if (old?.Completed != value?.Completed || old?.Pulses != value?.Pulses) Notify(nameof(Result));
        if (old?.Remaining != value?.Remaining) Notify(nameof(Remaining));
        if ((long)(old?.Elapsed.TotalSeconds ?? -1) != (long)(value?.Elapsed.TotalSeconds ?? -1)) Notify(nameof(Elapsed));
    }

    private void Set(MultiActionDefinition value)
    {
        if (draft == value || !CanEdit) return;
        draft = value;
        Edit();
    }

    private bool Assign(MultiActionDefinition value)
    {
        if (!CanEdit) return false;
        if (Stored.Output != value.Output && value.Output is { } output)
            value = value with
            {
                DoubleClick = output.Kind == InputKind.Mouse && value.DoubleClick,
                Position = output.IsPointer ? value.Position : PositionMode.Current,
                LockCursor = output.Kind == InputKind.Mouse && value.LockCursor,
                Point = output.IsPointer ? value.Point : default
            };
        var hold = Stored.HoldUs;
        if (Stored.Output is { IsDiscrete: true } && value.Output?.IsDiscrete != true)
        {
            hold = Math.Clamp(hold, AutomationRules.MinimumHoldUs, Stored.IntervalUs);
            value = value with { HoldUs = hold };
        }
        var candidate = Stored with { Output = value.Output, Start = value.Start, Stop = value.Stop,
            DoubleClick = value.DoubleClick, Position = value.Position, LockCursor = value.LockCursor,
            Point = value.Point, HoldUs = hold };
        if (board.TryCommit(candidate, native: true) is { } conflict)
        {
            board.Report(conflict);
            return false;
        }
        if (Stored.HoldUs != hold)
            Hold = new(hold, Edit);
        Stored = candidate;
        draft = value;
        if (value.Output is { IsPointer: false })
            x = y = "0";
        Edit();
        return true;
    }

    private void Edit()
    {
        SetStartError(null, false);
        Notify(string.Empty);
        if (!CanEdit) return;
        if (string.IsNullOrWhiteSpace(name) || name.Length > MultiActionRules.MaximumNameLength)
            SetError("Indica un nombre válido para esta acción.");
        else if (!Interval.TryGet(out var interval) || !Delay.TryGet(out var delay) || !Limit.TryGet(out var limit))
            SetError("Revisa las unidades de tiempo y sus límites.");
        else
        {
            var hold = draft.HoldUs;
            var repeats = draft.Count;
            var point = draft.Point;
            if (draft.Output?.IsDiscrete != true && !Hold.TryGet(out hold))
                SetError("Revisa la duración de pulsación.");
            else if (Limited && (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out repeats) || repeats < 1))
                SetError("Introduce una cantidad positiva.");
            else if (Fixed && Pointer && !TryPosition(out point))
                SetError("Indica coordenadas de un monitor activo.");
            else
            {
                var updated = draft with { Name = name.Trim(), IntervalUs = interval, HoldUs = hold,
                    DelayUs = delay, LimitUs = limit, Point = point, Count = repeats };
                var message = board.TryCommit(updated, native: false);
                SetError(message);
                if (message is null) Stored = draft = updated;
            }
        }
        RefreshControls();
        board.DraftChanged();
    }

    private bool TryPosition(out ScreenPoint point)
    {
        point = default;
        if (!int.TryParse(x, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var px) ||
            !int.TryParse(y, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var py))
            return false;
        point = new(px, py);
        return session.Contains(point);
    }

    private void SetError(string? value)
    {
        if (error == value) return;
        error = value;
        Notify(nameof(Error));
        Notify(nameof(HasError));
        Notify(nameof(State));
    }

    internal void SetStartError(string? message, bool unavailable)
    {
        if (startError == message && shortcutUnavailable == unavailable)
            return;
        startError = message;
        shortcutUnavailable = unavailable;
        Notify(nameof(Error));
        Notify(nameof(HasError));
        Notify(nameof(State));
    }
}
