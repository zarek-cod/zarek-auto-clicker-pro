using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.Services.Navigation;
using Zarek.AutoClicker.Desktop.ViewModels.Autoclicker;
using Zarek.AutoClicker.Desktop.ViewModels.Diagnostics;
using Zarek.AutoClicker.Desktop.ViewModels.MultiAction;
using Zarek.AutoClicker.Storage.Settings;
using Zarek.AutoClicker.Storage.Diagnostics;
using Zarek.AutoClicker.Windows.Input.Capture;

namespace Zarek.AutoClicker.Desktop.ViewModels.Shell;

public sealed class ShellViewModel : Observable
{
    private readonly SessionController session;
    private readonly PreferencesStore store;
    private readonly DispatcherTimer flush;
    private Preferences preferences;
    private bool savePending;
    private EngineSnapshot snapshot = new(EngineState.Idle);

    internal ShellViewModel(SessionController session, PreferencesStore store, Func<string, bool> confirm,
        Func<bool, string?> selectFile)
    {
        this.session = session;
        this.store = store;
        var (value, notice) = store.Load();
        preferences = value;
        Notifications.Show(notice);
        var technicalLog = new DiagnosticLog(Path.GetDirectoryName(store.PathToFile)!);
        session.TechnicalError += technicalLog.Record;
        Diagnostics = new(session, Notifications, () => ListeningLabel);
        var defaultPick = InputBinding.Key(0x0D);
        session.PositionShortcut = value.PositionShortcut ?? defaultPick;
        PositionShortcut = new(session, SelectionMode.Shortcut, () => session.PositionShortcut, input =>
        {
            if (input is { } binding && !AutomationRules.ValidPositionShortcut(binding))
            {
                Notifications.Show("Elige un atajo de teclado distinto de Esc y de la parada de emergencia.");
                return false;
            }
            session.PositionShortcut = input ?? defaultPick;
            Write(preferences with { PositionShortcut = input });
            return true;
        }, () => session.Foreground && !session.Armed && !session.Busy);
        session.StateChanged += PositionShortcut.Refresh;
        flush = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        flush.Tick += (_, _) => Flush();
        Autoclicker = new(session, value.Automation, automation => Write(preferences with { Automation = automation }));
        MultiAction = new(session, value.MultiAction ?? MultiActionProfile.Empty,
            multi => Write(preferences with { MultiAction = multi }), Notifications, confirm, selectFile);
        Autoclicker.CaptureMessage += Notifications.Show;
        session.Notice += Notifications.Show;
        session.StateChanged += Update;
        session.StatisticsChanged += UpdateStatistics;
        Autoclicker.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(AutoclickerViewModel.TargetHz))
                Notify(nameof(TargetHz));
        };
        Start = new(() =>
        {
            if (Navigation.Current == Page.MultiAction) MultiAction.StartAll.Execute(null);
            else session.StartFromButton();
        }, () => Navigation.Current == Page.MultiAction ? MultiAction.StartAll.CanExecute(null) : !session.Busy && !session.Capturing);
        Navigation.PropertyChanged += (_, _) =>
        {
            session.CancelCapture();
            Start.Refresh();
            Notify(nameof(ShowMultiSummary));
            Notify(nameof(TargetHz));
        };
        MultiAction.StartAll.CanExecuteChanged += (_, _) => Start.Refresh();
        MultiAction.PropertyChanged += (_, e) =>
        {
            if (ShowMultiSummary && (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(MultiActionViewModel.Target)))
                Notify(nameof(TargetHz));
        };
        Stop = new(() => session.Stop(), () => session.Busy);
        Arm = new(session.ToggleArmed, () => !session.Busy && !session.Capturing);
        Restore = new(() =>
        {
            if (confirm("¿Restaurar los valores iniciales de la aplicación?"))
                Reset(delete: false);
        }, () => !session.Armed && !session.Busy);
        Delete = new(() =>
        {
            if (confirm("¿Eliminar las preferencias locales y cargar los valores iniciales?"))
                Reset(delete: true);
        }, () => !session.Armed && !session.Busy);
    }

    public Product Product => Product.Current;
    public NavigationModel Navigation { get; } = new();
    public Notifications Notifications { get; } = new();
    public AutoclickerViewModel Autoclicker { get; }
    public MultiActionViewModel MultiAction { get; }
    public BindingSlot PositionShortcut { get; }
    public DiagnosticViewModel Diagnostics { get; }
    public Command Start { get; }
    public Command Stop { get; }
    public Command Arm { get; }
    public Command Restore { get; }
    public Command Delete { get; }
    public bool MinimizeToTray { get => preferences.MinimizeToTray; set => Write(preferences with { MinimizeToTray = value }); }
    public bool Animations { get => preferences.Animations; set => Write(preferences with { Animations = value }); }
    public bool ListenWhileOpen { get => preferences.ListenWhileOpen; set => Write(preferences with { ListenWhileOpen = value }); }
    public bool Armed => session.Armed;
    public bool SelectingPosition => session.Picking;
    public string SettingsPath => PreferencesStore.DisplayPath;
    public string Version => $"v{Product.Version}";
    public string Copyright => $"© {Product.CopyrightYear} {Product.PublisherDisplayName}";
    public bool ShowMultiSummary => Navigation.Current == Page.MultiAction || session.MultiBusy;
    public string State => snapshot.State switch
    {
        EngineState.Armed => "Esperando",
        EngineState.Running => "En ejecución",
        EngineState.Stopping => "Deteniendo",
        EngineState.Faulted => "Error",
        _ when Armed => "Armado",
        _ when snapshot.Reason == StopReason.Emergency => "Emergencia",
        _ when snapshot.Reason == StopReason.Safety => "Parada segura",
        _ when snapshot.Reason == StopReason.Limit => "Límite alcanzado",
        _ when snapshot.Reason == StopReason.Completed => "Completado",
        _ when snapshot.Reason == StopReason.Requested => "Detenido",
        _ => "En espera"
    };
    public bool Live => snapshot.State == EngineState.Running;
    public bool Listening => session.Listening;
    public string ListeningLabel => session.AutoListening ? "En segundo plano" :
        session.AutoSuspended ? "Escucha pausada" : Armed ? "Armado manual" :
        !Listening ? "Escucha desactivada" : session.Foreground ? "Solo en la ventana" : "Durante la sesión";
    public bool Faulted => snapshot.State == EngineState.Faulted;
    public string Actions => snapshot.Actions.ToString("N0");
    public string Pulses => snapshot.Pulses.ToString("N0");
    public string Measured => snapshot.MeasuredHz > 0 ? $"{snapshot.MeasuredHz:0.00} Hz" : "—";
    public string Elapsed => $"{(int)snapshot.Elapsed.TotalHours:00}:{snapshot.Elapsed.Minutes:00}:{snapshot.Elapsed.Seconds:00}";
    public string TargetHz => snapshot.TargetHz > 0 && session.Busy ? $"{snapshot.TargetHz:0.00} Hz" :
        ShowMultiSummary ? MultiAction.Target : Autoclicker.TargetHz;
    public bool RateLimited => snapshot.Actions >= 8 && snapshot.MeasuredHz > 0 &&
        snapshot.MeasuredHz < snapshot.TargetHz * 0.9;
    public string ArmLabel => session.AutoListening ? "Pausar" : session.AutoSuspended ? "Reactivar" : Armed ? "Desarmar" : "Armar";
    public string Completion => snapshot.Reason switch
    {
        StopReason.Emergency => "Parada de emergencia",
        StopReason.Safety => "Parada de seguridad",
        StopReason.Limit => "Límite alcanzado",
        StopReason.Completed => "Sesión completada",
        StopReason.Requested => "Sesión detenida",
        StopReason.PhysicalConflict => "Detenida por uso manual de la entrada",
        _ => string.Empty
    };

    private void Update()
    {
        Start.Refresh();
        Stop.Refresh();
        Arm.Refresh();
        Restore.Refresh();
        Delete.Refresh();
        snapshot = session.Snapshot;
        Notify(string.Empty);
    }

    private void UpdateStatistics()
    {
        var next = session.Snapshot;
        if (snapshot.TargetHz != next.TargetHz) { snapshot = snapshot with { TargetHz = next.TargetHz }; Notify(nameof(TargetHz)); }
        if (snapshot.Actions != next.Actions) { snapshot = snapshot with { Actions = next.Actions }; Notify(nameof(Actions)); }
        if (snapshot.Pulses != next.Pulses) { snapshot = snapshot with { Pulses = next.Pulses }; Notify(nameof(Pulses)); }
        if (snapshot.MeasuredHz != next.MeasuredHz)
        {
            snapshot = snapshot with { MeasuredHz = next.MeasuredHz };
            Notify(nameof(Measured));
            Notify(nameof(RateLimited));
        }
        if ((long)snapshot.Elapsed.TotalSeconds != (long)next.Elapsed.TotalSeconds)
        {
            snapshot = snapshot with { Elapsed = next.Elapsed };
            Notify(nameof(Elapsed));
        }
    }

    internal void InitializeListening() => session.SetAutoListening(preferences.ListenWhileOpen);

    private void Write(Preferences value)
    {
        if (preferences == value)
            return;
        var animationChanged = preferences.Animations != value.Animations;
        var listeningChanged = preferences.ListenWhileOpen != value.ListenWhileOpen;
        preferences = value;
        if (animationChanged)
        {
            ApplyMotion();
            Notify(nameof(Animations));
        }
        if (listeningChanged)
        {
            session.SetAutoListening(value.ListenWhileOpen);
            Notify(nameof(ListenWhileOpen));
        }
        Notify(nameof(MinimizeToTray));
        savePending = true;
        flush.Stop();
        flush.Start();
    }

    internal void ApplyMotion()
    {
        var enabled = Animations && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        Application.Current.Resources["MotionDuration"] = new Duration(TimeSpan.FromMilliseconds(enabled ? 140 : 0));
    }

    internal void Flush()
    {
        flush.Stop();
        if (!savePending)
            return;
        try
        {
            store.Save(preferences);
            savePending = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notifications.Show("No se pudieron guardar las preferencias locales.");
        }
    }

    private void Reset(bool delete)
    {
        var defaults = Product.CreateDefaults();
        if (delete)
        {
            try { store.Delete(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Notifications.Show("No se pudieron eliminar las preferencias locales.");
                return;
            }
            savePending = false;
            flush.Stop();
            preferences = defaults;
            ApplyMotion();
            InitializeListening();
        }
        else
            Write(defaults);
        Autoclicker.Set(defaults.Automation);
        MultiAction.Load(MultiActionProfile.Empty);
        session.PositionShortcut = defaults.PositionShortcut ?? InputBinding.Key(0x0D);
        PositionShortcut.Refresh();
        Notify(string.Empty);
        Notifications.Show(delete ? "Se eliminaron las preferencias locales." : "Se restauraron los valores iniciales.");
    }
}
