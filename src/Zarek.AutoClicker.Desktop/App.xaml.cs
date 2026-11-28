using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.Views.Shell;
using Zarek.AutoClicker.Storage.Settings;
using Zarek.AutoClicker.Windows.Cursor;

namespace Zarek.AutoClicker.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--cursor-watch")
            return CursorWatchdog.Run(args);

        using var instance = new Mutex(true, @"Local\Zarek.AutoClickerPro", out var created);
        if (!created)
        {
            MessageBox.Show("Ya hay una instancia abierta. Puedes encontrarla en la bandeja del sistema.", Product.Current.ProductName);
            return 1;
        }

        var culture = CultureInfo.GetCultureInfo(Product.Current.Culture);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

}

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeBehavior.Install();
        Resources["BodyFont"] = new FontFamily(Product.Current.Branding.FontFamily);
        MainWindow = new ShellWindow();
        MainWindow.Show();
    }
}
