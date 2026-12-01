using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Desktop.Controls.ActionCard;
using Zarek.AutoClicker.Desktop.Controls.Dialogs;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Desktop.ViewModels.Shell;
using Zarek.AutoClicker.Desktop.Views.Shell;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class VisualEvidence
{
    public static int Run(string output, bool multi = false, bool fix = false, bool critical = false)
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
                if (critical)
                {
                    await Critical(model);
                    return;
                }
                if (fix)
                {
                    await MultiFix(model);
                    return;
                }
                if (multi)
                {
                    await Multi(model);
                    return;
                }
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
            finally { shell.Close(); }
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

        async Task Multi(ShellViewModel model)
        {
            shell.Height = 990;
            await Layout();
            Save("14-autoclicker");
            model.Navigation.MultiAction.Execute(null);
            await Layout();
            Save("01-sin-acciones");
            var items = new[]
            {
                Definition("Atajo 1", InputBinding.Key('1'), 100_000),
                Definition("Atajo 6", InputBinding.Key('6'), 50_000),
                Definition("Letra B", InputBinding.Key('B'), 250_000),
                Definition("Clic derecho", InputBinding.Mouse(MouseButton.Right), 500_000),
                Definition("Clic izquierdo", InputBinding.Mouse(MouseButton.Left), 1_000_000),
                Definition("Botón lateral", InputBinding.Mouse(MouseButton.X1), 200_000)
            };
            foreach (var count in new[] { 1, 3, 6 })
            {
                model.MultiAction.Load(new(items[..count]));
                await Layout();
                Save($"0{count switch { 1 => 2, 3 => 3, _ => 4 }}-acciones-{count}");
            }
            var scroller = (ScrollViewer)shell.FindName("PageScroll");
            scroller.ScrollToEnd();
            await Layout();
            Save("04b-acciones-6-desplazadas");
            scroller.ScrollToTop();
            var first = model.MultiAction.Cards[0].Output;
            first.SetFeedback(CaptureFeedback.Listening);
            await Layout();
            Save("05-capsula-en-captura");
            first.SetFeedback(CaptureFeedback.Assigned);
            model.MultiAction.Cards[3].Name = "Botón de prueba";
            model.MultiAction.Cards[3].Output.ApplyCaptured(InputBinding.Mouse(MouseButton.Middle));
            await Layout();
            Save("06-boton-del-raton-asignado");
            model.MultiAction.Cards[1].Output.ApplyCaptured(items[0].Output);
            await Layout();
            Save("07-entrada-duplicada");
            model.Notifications.Dismiss.Execute(null);

            model.MultiAction.Load(new([items[3] with { Position = PositionMode.Fixed, Point = new(550, 320) }, items[0]]));
            await Layout();
            var cards = Descendants<ActionCard>(shell).ToArray();
            FindExpander(cards[0]).IsExpanded = true;
            await Layout();
            Save("08-tiempos-avanzados");
            var pick = Descendants<Button>(cards[0]).Single(x => Equals(x.Content, app.FindResource("TextPick")));
            pick.BringIntoView();
            await Layout();
            Save("09-coordenadas-fijas");
            FindExpander(cards[0]).IsExpanded = false;
            model.Navigation.Autoclicker.Execute(null);
            model.Navigation.MultiAction.Execute(null);
            model.MultiAction.Load(new(items[..3]));
            model.MultiAction.StartAll.Execute(null);
            await Task.Delay(650);
            await Layout();
            if (model.MultiAction.Active != 3)
                throw new InvalidOperationException(model.Notifications.Message ?? "No se iniciaron las tres acciones de la sonda visual.");
            Save("10-en-ejecucion");
            model.MultiAction.Cards[0].Stop.Execute(null);
            await Task.Delay(350);
            await Layout();
            if (model.MultiAction.Active != 2)
                throw new InvalidOperationException("La detención individual de la sonda visual no dejó dos acciones activas.");
            Save("11-detencion-individual");
            model.MultiAction.StopAll.Execute(null);
            await Task.Delay(250);
            shell.Width = 760;
            shell.Height = 650;
            await Layout();
            Save("12-ventana-compacta");
            foreach (var scale in new[] { 1.25, 1.5, 2.0 })
            {
                shell.Width = Math.Min(1170, Math.Floor(1920 / scale));
                shell.Height = Math.Min(990, Math.Floor(1080 / scale));
                await Layout();
                Save($"13-disposicion-dpi-{scale * 100:0}");
            }

            static MultiActionDefinition Definition(string name, InputBinding output, long interval) =>
                new(Guid.NewGuid(), name, Output: output, IntervalUs: interval);
        }

        async Task MultiFix(ShellViewModel model)
        {
            shell.Height = 960;
            model.Navigation.MultiAction.Execute(null);
            var keyboard = new MultiActionDefinition(Guid.NewGuid(), "Tecla B", Output: InputBinding.Key('B'));
            var mouse = new MultiActionDefinition(Guid.NewGuid(), "Clic izquierdo a 8 ms", Output: InputBinding.Mouse(MouseButton.Left),
                IntervalUs: 8_000, HoldUs: 8_000, Position: PositionMode.Fixed, Point: new(550, 320));
            model.MultiAction.Load(new([mouse, keyboard]));
            await Layout();
            Save("01-tarjetas-raton-y-teclado");
            var mouseCard = model.MultiAction.Cards[0];
            mouseCard.Hold.Milliseconds = "9";
            await Layout();
            if (!mouseCard.HasError || !mouseCard.Error!.Contains("supera el intervalo"))
                throw new InvalidOperationException("La tarjeta no mostró el error de duración esperado.");
            Save("02-duracion-incompatible");

            mouseCard.Hold.Milliseconds = "8";
            model.MultiAction.Load(new([mouse with { Name = "Rueda hacia abajo", Output = InputBinding.Wheel(WheelDirection.Down),
                HoldUs = 0 }, keyboard]));
            await Layout();
            Save("03-tarjeta-rueda");
            var wheel = model.MultiAction.Cards[0];
            wheel.Output.ApplyCaptured(InputBinding.Key('1'));
            if (wheel.Pointer || wheel.Fixed || !wheel.Pressable || !wheel.Hold.TryGet(out var hold) || hold != 1_000)
                throw new InvalidOperationException("La transición de rueda a teclado no normalizó la configuración.");
            await Layout();
            Save("04-conversion-a-teclado");
        }

        async Task Critical(ShellViewModel model)
        {
            shell.Height = 1000;
            model.Navigation.MultiAction.Execute(null);
            var click = new MultiActionDefinition(Guid.NewGuid(), "Clic izquierdo", Output: InputBinding.Mouse(MouseButton.Left),
                IntervalUs: 9_001, HoldUs: 8_000, LimitUs: 1, Position: PositionMode.Fixed, Point: new(550, 320));
            model.MultiAction.Load(new([click, new(Guid.NewGuid(), "Teclado", Output: InputBinding.Key('B'))]));
            await Layout();
            Save("01-limite-de-un-microsegundo");
            var card = model.MultiAction.Cards[0];
            card.ClearLimit.Execute(null);
            if (card.Stored.LimitUs != 0 || card.LimitTooShort)
                throw new InvalidOperationException("Quitar límite no devolvió la tarjeta a tiempo ilimitado.");
            await Layout();
            Save("02-posicion-fija-sin-limite");

            shell.Height = 1050;
            model.Navigation.Settings.Execute(null);
            await Layout();
            var expander = Descendants<Expander>(shell).Single(item => Equals(item.Header, app.FindResource("TextDiagnostics")));
            expander.IsExpanded = true;
            model.Diagnostics.Refresh.Execute(null);
            await Layout();
            ((ScrollViewer)shell.FindName("PageScroll")).ScrollToTop();
            await Layout();
            Save("03-diagnostico-y-atajo-de-posicion");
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
        => Descendants<Expander>(parent).First();

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T match)
            yield return match;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(parent, i)))
                yield return child;
    }
}
