using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Desktop.Controls.PositionPicker;
using Zarek.AutoClicker.Desktop.Controls.Dialogs;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.Services.Navigation;
using Zarek.AutoClicker.Desktop.Services.Tray;
using Zarek.AutoClicker.Desktop.ViewModels.Shell;
using Zarek.AutoClicker.Storage.Settings;
using Zarek.AutoClicker.Windows.Input.Capture;
using MouseButton = Zarek.AutoClicker.Core.Models.MouseButton;

namespace Zarek.AutoClicker.Desktop.Views.Shell;

public partial class ShellWindow : Window
{
    private SessionController? session;
    private ShellViewModel? viewModel;
    private TrayService? tray;
    private readonly PreferencesStore store;
    private readonly IInputOutput? output;
    private readonly PositionOverlay overlay = new();
    private bool closing, closedSafely, confirming;

    public ShellWindow() : this(new PreferencesStore()) { }

    internal ShellWindow(PreferencesStore store, IInputOutput? output = null)
    {
        this.store = store;
        this.output = output;
        InitializeComponent();
        Icon = Branding.Icon;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        session = new((HwndSource)PresentationSource.FromVisual(this), output)
        {
            ShortcutStartBlock = ShortcutStartBlock
        };
        viewModel = new(session, store, Confirm, SelectActionFile);
        DataContext = viewModel;
        viewModel.ApplyMotion();
        viewModel.Navigation.PropertyChanged += (_, _) =>
        {
            PageScroll.ScrollToTop();
            ThemeBehavior.Enter(PageScroll);
        };
        session.StateChanged += UpdateTransientUi;
        tray = new(ShowFromTray, () => session.Stop(), Close);
        viewModel.InitializeListening();
        UpdateTransientUi();
    }

    private string? ShortcutStartBlock(PhysicalEvent value)
    {
        if (confirming)
            return "Cierra el cuadro de diálogo para iniciar con un atajo.";
        if (!IsActive)
            return null;
        var control = value.Control;
        if (control.IsPointer && (control.Kind != InputKind.Mouse || control.Code <= (int)MouseButton.Middle) &&
            new Rect(RenderSize).Contains(PointFromScreen(new Point(value.Point.X, value.Point.Y))))
            return "Usa ese atajo de ratón fuera de la ventana de ZAREK.";
        if (control.Kind == InputKind.Keyboard && control.Code is not (>= 0x70 and <= 0x87) &&
            Keyboard.FocusedElement is TextBoxBase { IsReadOnly: false })
            return "Sal del campo de edición para usar este atajo de teclado. Las teclas de función siguen disponibles.";
        return null;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        session?.SetActive(true);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        session?.SetActive(false);
        base.OnDeactivated(e);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && viewModel?.MinimizeToTray == true)
            Hide();
        session?.SetVisible(IsVisible && WindowState != WindowState.Minimized);
        UpdateTransientUi();
    }

    private bool Confirm(string text)
    {
        confirming = true;
        try { return new ConfirmationDialog(this, text).ShowDialog() == true; }
        finally { confirming = false; }
    }

    private string? SelectActionFile(bool export)
    {
        confirming = true;
        try
        {
            FileDialog dialog = export
                ? new SaveFileDialog { FileName = "zarek-multiaccion.json", Title = "Exportar Multiacción" }
                : new OpenFileDialog { Title = "Importar Multiacción" };
            dialog.Filter = "Configuración JSON (*.json)|*.json";
            dialog.DefaultExt = ".json";
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }
        finally { confirming = false; }
    }

    private void UpdateTransientUi()
    {
        if (viewModel is null || session is null || closing)
            return;
        tray?.Set(!IsVisible || WindowState == WindowState.Minimized || session.Busy || session.Armed || session.AutoListening,
            session.Busy, session.Busy ? viewModel.State : viewModel.ListeningLabel);
        if (viewModel.SelectingPosition)
        {
            try { overlay.Show(session.PickerInstructions((string)FindResource("TextPickHint"))); }
            catch (InvalidOperationException error)
            {
                overlay.Close();
                session.CancelCapture(error.Message);
            }
        }
        else
            overlay.Close();
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        UpdateTransientUi();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (!closedSafely && session is not null)
        {
            e.Cancel = true;
            if (closing)
                return;
            closing = true;
            await System.Windows.Threading.Dispatcher.Yield();
            overlay.Close();
            await session.CloseAsync();
            viewModel?.Flush();
            tray?.Dispose();
            session.Dispose();
            closedSafely = true;
            Close();
            return;
        }
        base.OnClosing(e);
    }

    private void MinimizeClicked(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void MaximizeClicked(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    private void CloseClicked(object sender, RoutedEventArgs e) => Close();
}
