using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Desktop.Controls.Dialogs;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.ViewModels.Shell;
using Zarek.AutoClicker.Desktop.Views.Shell;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class VisualEvidence
{
    public static int Run(string output)
    {
        Directory.CreateDirectory(output);
        var temporary = Directory.CreateTempSubdirectory("Zarek-validacion-");
        var culture = CultureInfo.GetCultureInfo(Product.Current.Culture);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/Zarek.AutoClicker.Desktop;component/Resources/Themes/Electric.xaml", UriKind.Relative)
        });
        ThemeBehavior.Install();
        app.Resources["BodyFont"] = new FontFamily(Product.Current.Branding.FontFamily);
        var store = new PreferencesStore(temporary.FullName);
        var shell = new ShellWindow(store, new LocalVisualOutput())
        {
            ShowActivated = false, ShowInTaskbar = false, IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -12000, Top = -12000
        };
        var result = 0;
        shell.Loaded += async (_, _) =>
        {
            try
            {
                await Layout();
                var model = (ShellViewModel)shell.DataContext;
                model.Animations = false;
                Save("01-autoclicker");
                model.Navigation.Settings.Execute(null);
                await Layout();
                Save("02-configuracion");
                var confirmation = new ConfirmationDialog(shell, "¿Restaurar los valores iniciales de la aplicación?")
                    { ShowActivated = false };
                confirmation.Show();
                await Layout();
                confirmation.UpdateLayout();
                Save("11-confirmacion", confirmation);
                confirmation.Close();
                model.Navigation.About.Execute(null);
                await Layout();
                Save("03-acerca-de");
                model.Navigation.Autoclicker.Execute(null);
                shell.Width = 790;
                shell.Height = 600;
                await Layout();
                Save("04-ventana-estrecha");
                shell.Width = 1170;
                shell.Height = 900;
                model.Autoclicker.Fixed = true;
                model.Autoclicker.Limited = true;
                await Layout();
                FindExpander(shell).IsExpanded = true;
                await Layout();
                Save("05-posicion-y-tiempos");
                var defaults = Product.Current.CreateDefaults().Automation;
                shell.Height = 752;
                model.Autoclicker.Set(defaults);
                model.Autoclicker.OnCaptured(CaptureTarget.Start, defaults.Stop);
                await Layout();
                Save("08-conflicto");
                model.Notifications.Dismiss.Execute(null);
                model.Autoclicker.OnCaptured(CaptureTarget.Start, defaults.Start);
                model.Autoclicker.Set(defaults with { Repeat = RepeatMode.Count, Count = 24, IntervalUs = 70_000,
                    Start = InputBinding.Key(0x82, modifiers: Modifiers.Control | Modifiers.Alt),
                    Stop = InputBinding.Key(0x83, modifiers: Modifiers.Control | Modifiers.Alt) });
                model.Start.Execute(null);
                await Task.Delay(650);
                await Layout();
                if (!model.Live)
                    throw new InvalidOperationException(model.Notifications.Message ?? "La sonda visual no pudo iniciar el motor de prueba.");
                Save("09-activo");
                model.Stop.Execute(null);
                await Task.Delay(250);
                model.ListenWhileOpen = true;
                if (model.ListeningLabel != "En segundo plano")
                    throw new InvalidOperationException(model.Notifications.Message ?? "No se habilitó la escucha automática.");
                model.Navigation.Settings.Execute(null);
                await Layout();
                Save("12-escucha-automatica");
                model.Arm.Execute(null);
                if (model.ListeningLabel != "Escucha pausada")
                    throw new InvalidOperationException("No se pausó la escucha automática.");
                model.ListenWhileOpen = false;
                model.Navigation.Autoclicker.Execute(null);
                model.Autoclicker.Set(defaults);
                foreach (var scale in new[] { 1.25, 1.5, 2.0 })
                {
                    shell.Width = Math.Min(1170, Math.Floor(1920 / scale));
                    shell.Height = Math.Min(752, Math.Floor(1040 / scale));
                    await Layout();
                    Save($"dpi-layout-{scale * 100:0}");
                }
            }
            catch (Exception error)
            {
                result = 1;
                File.WriteAllText(Path.Combine(output, "error-visual.txt"), error.ToString());
            }
            shell.Close();
        };
        try
        {
            app.Run(shell);
            return result;
        }
        finally { store.Delete(); }

        async Task Layout()
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            shell.UpdateLayout();
        }

        void Save(string name, Window? window = null)
        {
            var view = (FrameworkElement)(window ?? shell).Content;
            var size = view.RenderSize;
            var dpi = VisualTreeHelper.GetDpi(view);
            var target = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX),
                (int)Math.Ceiling(size.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            target.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using var file = File.Create(Path.Combine(output, name + ".png"));
            encoder.Save(file);
        }
    }

    private sealed class LocalVisualOutput : IInputOutput
    {
        public void Press(InputBinding input) { }
        public void Release(InputBinding input) { }
        public void Scroll(WheelDirection direction) { }
    }

    private static Expander FindExpander(DependencyObject parent)
    {
        var pending = new Stack<DependencyObject>();
        pending.Push(parent);
        while (pending.TryPop(out var visual))
        {
            if (visual is Expander result)
                return result;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                pending.Push(VisualTreeHelper.GetChild(visual, i));
        }
        throw new InvalidOperationException("No se encontró la sección de tiempos avanzados.");
    }
}
