using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Zarek.AutoClicker.Desktop.Controls.PositionPicker;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.Services.Tray;
using Zarek.AutoClicker.Desktop.ViewModels.Shell;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Desktop.Views.Shell;

public partial class ShellWindow : Window
{
    private SessionController? session;
    private ShellViewModel? viewModel;
    private TrayService? tray;
    private readonly PreferencesStore store;
    private readonly PositionOverlay overlay = new();
    private bool closing, closedSafely;

    public ShellWindow() : this(new PreferencesStore()) { }

    internal ShellWindow(PreferencesStore store)
    {
        this.store = store;
        InitializeComponent();
        Icon = Branding.Icon;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        session = new((HwndSource)PresentationSource.FromVisual(this))
        {
            EditingText = () => Keyboard.FocusedElement is TextBoxBase
        };
        viewModel = new(session, store, Confirm);
        DataContext = viewModel;
        viewModel.ApplyMotion();
        viewModel.Navigation.PropertyChanged += (_, _) => PageScroll.ScrollToTop();
        session.StateChanged += UpdateTransientUi;
        tray = new(ShowFromTray, () => session.Stop(), Close);
        UpdateTransientUi();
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
        UpdateTransientUi();
    }

    private bool Confirm(string text) => MessageBox.Show(this, text, Product.Current.ProductName,
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void UpdateTransientUi()
    {
        if (viewModel is null || session is null || closing)
            return;
        tray?.Set(!IsVisible || WindowState == WindowState.Minimized || session.Busy || session.Armed, session.Busy, viewModel.State);
        if (viewModel.SelectingPosition)
        {
            try { overlay.Show((string)FindResource("TextPickHint")); }
            catch (InvalidOperationException)
            {
                overlay.Close();
                session.CancelCapture("No se pudo mostrar el selector de posición.");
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
