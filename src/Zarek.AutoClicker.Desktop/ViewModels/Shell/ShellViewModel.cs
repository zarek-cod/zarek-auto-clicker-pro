using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.Services.Navigation;
using Zarek.AutoClicker.Desktop.ViewModels.Autoclicker;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Desktop.ViewModels.Shell;

public sealed class ShellViewModel : Observable
{
    private readonly SessionController session;
    private readonly PreferencesStore store;
    private readonly DispatcherTimer flush;
    private Preferences preferences;
    private bool savePending;
    private EngineSnapshot snapshot = new(EngineState.Idle);

    internal ShellViewModel(SessionController session, PreferencesStore store, Func<string, bool> confirm)
    {
        this.session = session;
        this.store = store;
        var (value, notice) = store.Load();
        preferences = value;
        Notifications.Show(notice);
        flush = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        flush.Tick += (_, _) => Flush();
        Autoclicker = new(session, value.Automation, automation => Write(preferences with { Automation = automation }));
        Autoclicker.CaptureMessage += Notifications.Show;
        session.Notice += Notifications.Show;
        session.StateChanged += Update;
        Navigation.PropertyChanged += (_, _) => session.CancelCapture();
        Start = new(session.StartFromButton, () => !session.Busy && session.Capture is null);
        Stop = new(() => session.Stop(), () => session.Busy);
        Arm = new(session.ToggleArmed, () => !session.Busy && session.Capture is null);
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
    public Command Start { get; }
    public Command Stop { get; }
    public Command Arm { get; }
    public Command Restore { get; }
    public Command Delete { get; }
    public bool MinimizeToTray { get => preferences.MinimizeToTray; set => Write(preferences with { MinimizeToTray = value }); }
    public bool Animations { get => preferences.Animations; set => Write(preferences with { Animations = value }); }
    public bool Armed => session.Armed;
    public bool SelectingPosition => session.Capture == CaptureTarget.Position;
    public string SettingsPath => PreferencesStore.DisplayPath;
    public string Version => $"v{Product.Version}";
    public string Copyright => $"© {Product.CopyrightYear} {Product.PublisherDisplayName}";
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
    public bool Live => snapshot.State == EngineState.Running || Armed;
    public bool Faulted => snapshot.State == EngineState.Faulted;
    public string Actions => snapshot.Actions.ToString("N0");
    public string Pulses => snapshot.Pulses.ToString("N0");
    public string Measured => snapshot.MeasuredHz > 0 ? $"{snapshot.MeasuredHz:0.00} Hz" : "—";
    public string Elapsed => $"{(int)snapshot.Elapsed.TotalHours:00}:{snapshot.Elapsed.Minutes:00}:{snapshot.Elapsed.Seconds:00}";
    public string ArmLabel => Armed ? "Desarmar" : "Armar";
    public string Completion => snapshot.Reason switch
    {
        StopReason.Emergency => "Parada de emergencia",
        StopReason.Safety => "Parada de seguridad",
        StopReason.Limit => "Límite alcanzado",
        StopReason.Completed => "Sesión completada",
        StopReason.Requested => "Sesión detenida",
        _ => string.Empty
    };

    private void Update()
    {
        snapshot = session.Snapshot;
        foreach (var command in new[] { Start, Stop, Arm, Restore, Delete })
            command.Refresh();
        Notify(string.Empty);
    }

    private void Write(Preferences value)
    {
        if (preferences == value)
            return;
        var animationChanged = preferences.Animations != value.Animations;
        preferences = value;
        if (animationChanged)
        {
            ApplyMotion();
            Notify(nameof(Animations));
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
        }
        else
            Write(defaults);
        Autoclicker.Set(defaults.Automation);
        Notify(string.Empty);
        Notifications.Show(delete ? "Se eliminaron las preferencias locales." : "Se restauraron los valores iniciales.");
    }
}
