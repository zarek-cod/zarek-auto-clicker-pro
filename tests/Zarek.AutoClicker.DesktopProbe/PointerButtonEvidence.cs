using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Desktop.ViewModels.MultiAction;
using Zarek.AutoClicker.Desktop.ViewModels.Shell;
using Zarek.AutoClicker.Desktop.Views.Shell;
using Zarek.AutoClicker.Storage.Settings;
using Zarek.AutoClicker.Windows.Cursor;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;
using Zarek.AutoClicker.Windows.Input.Injection;
using InputBinding = Zarek.AutoClicker.Core.Models.InputBinding;
using MouseButton = Zarek.AutoClicker.Core.Models.MouseButton;

namespace Zarek.AutoClicker.DesktopProbe;

internal static class PointerButtonEvidence
{
    private static readonly InputBinding IndividualStart = InputBinding.Key(0x77);
    private static readonly InputBinding IndividualStop = InputBinding.Key(0x78);
    private static readonly InputBinding GlobalStart = InputBinding.Key(0x7A);
    private static readonly InputBinding GlobalStop = InputBinding.Key(0x74);

    public static async Task Run(Window receiver, List<object> rows, Func<int> received, Action reset,
        Func<int, bool, int>? hardware = null)
    {
        var app = Application.Current;
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/Zarek.AutoClicker.Desktop;component/Resources/Themes/Electric.xaml", UriKind.Relative)
        });
        app.Resources["BodyFont"] = new FontFamily(Product.Current.Branding.FontFamily);
        var temporary = Directory.CreateTempSubdirectory("Zarek-boton-");
        var store = new PreferencesStore(temporary.FullName);
        var defaults = Product.Current.CreateDefaults();
        store.Save(defaults with { Automation = defaults.Automation with { Stop = InputBinding.Key(0x73) } });
        var area = SystemParameters.WorkArea;
        receiver.Left = area.Right - receiver.ActualWidth;
        receiver.Top = area.Top + 28;
        var receiverHandle = new WindowInteropHelper(receiver).Handle;
        var cursor = new WindowsCursor();
        var output = new ReceiverOutput(receiverHandle, cursor);
        var shell = new ShellWindow(store, output)
        {
            Width = Math.Min(900, area.Width), Height = Math.Min(835, area.Height),
            ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = area.Left, Top = area.Top
        };
        var closed = new TaskCompletionSource();
        shell.Closed += (_, _) => closed.TrySetResult();
        try
        {
            shell.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var model = (ShellViewModel)shell.DataContext;
            model.Animations = false;
            model.Navigation.MultiAction.Execute(null);
            var target = Screen(receiver, new Point(receiver.ActualWidth * 0.75, receiver.ActualHeight / 2));
            if (hardware is not null)
            {
                await TestHardware(shell, model, receiver, target, rows, reset, hardware);
                return;
            }
            var mouse = new MultiActionDefinition(Guid.NewGuid(), "Izquierdo local", Output: InputBinding.Mouse(MouseButton.Left),
                IntervalUs: 8_000, HoldUs: 8_000, Repeat: RepeatMode.Count, Count: 12, Start: IndividualStart, Stop: IndividualStop);
            model.MultiAction.Load(new([mouse], GlobalStart, GlobalStop));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var button = Descendants<Button>(shell).First(x => x.DataContext is ActionCardViewModel card && ReferenceEquals(x.Command, card.Start));
            button.BringIntoView();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            shell.UpdateLayout();
            var startPoint = Screen(button, new Point(button.ActualWidth / 2, button.ActualHeight / 2));
            var shellHandle = new WindowInteropHelper(shell).Handle;
            if (!PointerEvidence.IsOver(shellHandle, startPoint))
                throw new InvalidOperationException("El botón Iniciar quedó cubierto. Amplía el área local de prueba.");
            cursor.Move(startPoint);
            reset();
            var provider = (IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!;
            provider.Invoke();
            await Task.Delay(325);
            var blocked = output.Rejected;
            var beforeMove = received();
            var waiting = model.MultiAction.Cards[0].State;
            cursor.Move(target);
            await AwaitState(() => received() >= 12 || model.MultiAction.Active == 0, 1500);
            await Task.Delay(230);
            rows.Add(new { title = "Botón Iniciar con puntero sobre ZAREK", beforeMove, afterMove = received(), blocked, cardState = waiting });

            mouse = mouse with { IntervalUs = 100_000, Position = PositionMode.Fixed, Point = target, Count = 4 };
            model.MultiAction.Load(new([mouse], GlobalStart, GlobalStop));
            shell.Activate();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var field = Descendants<TextBox>(shell).First(x => x.IsVisible && x.IsEnabled && x.DataContext is ActionCardViewModel);
            Keyboard.Focus(field);
            var focused = shell.IsActive && field.IsKeyboardFocused;
            if (!focused)
                throw new InvalidOperationException("No se pudo enfocar el campo de nombre en la ventana de prueba.");

            reset();
            Route(shell, IndividualStart, injected: true);
            await Task.Delay(250);
            var rejectedInjected = received() == 0;
            Route(shell, IndividualStart);
            await AwaitState(() => received() >= 4, 1600);
            await Task.Delay(240);
            rows.Add(new { title = "F8 con un campo editable enfocado, evento modelado", focused,
                rejectedInjected, received = received(), notice = model.Notifications.Message });

            model.MultiAction.Load(new([mouse with { Repeat = RepeatMode.Continuous }], GlobalStart, GlobalStop));
            model.ListenWhileOpen = true;
            shell.WindowState = WindowState.Minimized;
            receiver.Activate();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var listening = model.ListeningLabel;
            reset();
            Route(shell, IndividualStart);
            await AwaitState(() => received() >= 2, 1500);
            Route(shell, IndividualStop);
            await Task.Delay(260);
            var individualReceived = received();
            await Task.Delay(225);
            var individualStopped = individualReceived > 0 && received() == individualReceived;
            reset();
            Route(shell, GlobalStart);
            await AwaitState(() => received() >= 2, 1500);
            Route(shell, GlobalStop);
            await Task.Delay(260);
            var globalReceived = received();
            await Task.Delay(225);
            rows.Add(new { title = "Inicio y detención con ZAREK minimizado, eventos modelados", listening,
                individualReceived, individualStopped, globalReceived, globalStopped = globalReceived > 0 && globalReceived == received() });
        }
        finally
        {
            shell.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            store.Delete();
        }
    }

    private static async Task TestHardware(ShellWindow shell, ShellViewModel model, Window receiver, ScreenPoint target,
        List<object> rows, Action reset, Func<int, bool, int> received)
    {
        var text = (TextBlock)receiver.Content;
        var left = new MultiActionDefinition(Guid.NewGuid(), "Izquierdo local", Output: InputBinding.Mouse(MouseButton.Left),
            IntervalUs: 100_000, HoldUs: 8_000, Position: PositionMode.Fixed, Point: target, Start: IndividualStart, Stop: IndividualStop);
        var right = left with { Id = Guid.NewGuid(), Name = "Derecho local", Output = InputBinding.Mouse(MouseButton.Right),
            Start = InputBinding.Key('2'), Stop = null };
        var expected = new[] { IndividualStart, IndividualStop, GlobalStart, GlobalStop, InputBinding.Key('2'),
            InputBinding.Key('H'), InputBinding.Mouse(MouseButton.X1), InputBinding.Emergency };
        var arrivals = new Dictionary<(InputBinding Binding, bool Injected), int>();
        using var observer = new PhysicalInput
        {
            Track = key => expected.Any(binding => binding.SameControl(key)),
            Received = value =>
            {
                if (!receiver.IsActive || !value.Down || value.Repeated)
                    return false;
                foreach (var binding in expected)
                {
                    if (!binding.SameControl(value.Control) || binding.Modifiers != value.Modifiers)
                        continue;
                    var key = (binding, value.Injected);
                    arrivals[key] = arrivals.GetValueOrDefault(key) + 1;
                    break;
                }
                return false;
            }
        };
        if (!observer.Start())
            throw new InvalidOperationException("No se pudo comprobar el origen de los atajos en la sonda.");
        model.MultiAction.Load(new([left, right], GlobalStart, GlobalStop));
        model.ListenWhileOpen = true;
        shell.WindowState = WindowState.Minimized;
        receiver.Activate();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (model.ListeningLabel != "En segundo plano")
            throw new InvalidOperationException(model.Notifications.Message ?? "La escucha en segundo plano no se habilitó.");

        void LostFocus(object? sender, EventArgs e) => model.MultiAction.StopAll.Execute(null);
        receiver.Deactivated += LostFocus;
        try
        {
            reset();
            var started = await Step("1 de 6 · Pulsa físicamente F8 para iniciar el clic izquierdo.",
                () => model.MultiAction.Cards[0].Running && received(1, true) >= 2);
            if (started)
            {
                var stopped = await Step("1 de 6 · Pulsa ahora F9 para detener el clic izquierdo.", () => model.MultiAction.Cards[0].Running == false);
                rows.Add(new { trial = "F8 y F9 individuales, minimizada", passed = stopped && Balanced(1), count = received(1, true) });
            }
            else rows.Add(new { trial = "F8 y F9 individuales, minimizada", passed = false });
            await Stop();
            reset();

            started = await Step("2 de 6 · Pulsa físicamente 2 para iniciar el clic derecho.", () => received(2, true) >= 2);
            rows.Add(new { trial = "Número 2, clic derecho", passed = started, count = received(2, true) });
            await Stop();
            reset();

            started = await Step("3 de 6 · Pulsa F11 para iniciar ambos botones.", () => received(1, true) >= 2 && received(2, true) >= 2);
            if (started)
            {
                var stopped = await Step("3 de 6 · Pulsa F5 para detener ambas tarjetas.", () => model.MultiAction.Cards.All(card => !card.Running));
                rows.Add(new { trial = "F11 y F5 globales, minimizada", passed = stopped && Balanced(1) && Balanced(2),
                    left = received(1, true), right = received(2, true) });
            }
            else rows.Add(new { trial = "F11 y F5 globales, minimizada", passed = false });
            await Stop();
            reset();

            model.MultiAction.Load(new([right with { Start = InputBinding.Key('H'), Repeat = RepeatMode.WhilePressed }], Stop: GlobalStop));
            started = await Step("4 de 6 · Mantén pulsada H durante un segundo y suéltala.", () => received(2, true) >= 3);
            var released = started && await Step("4 de 6 · Suelta la tecla H.", () => !model.MultiAction.Cards[0].Running);
            rows.Add(new { trial = "Letra H en modo Mantener", passed = started && released && Balanced(2), count = received(2, true) });
            await Stop();
            reset();

            model.MultiAction.Load(new([right with { Start = InputBinding.Mouse(MouseButton.X1), Repeat = RepeatMode.Count, Count = 3 }]));
            started = await Step("5 de 6 · Pulsa el botón lateral 1 del ratón si lo tienes.", () => received(2, false) >= 3, 8000);
            rows.Add(new { trial = "Botón lateral 1, clic derecho", passed = started && Balanced(2), count = received(2, true) });
            await Stop();
            reset();

            model.MultiAction.Load(new([left with { IntervalUs = 1_100_000, HoldUs = 900_000 }]));
            started = await Step("6 de 6 · Pulsa F8. Cuando te lo pida la ventana, usa Ctrl + Shift + F10.", () => received(1, true) >= 1);
            var emergency = started && await Step("6 de 6 · Pulsa físicamente Ctrl + Shift + F10 ahora.",
                () => model.MultiAction.Cards[0].State == "Parada de emergencia");
            rows.Add(new { trial = "Ctrl + Shift + F10 físico", passed = emergency && Balanced(1),
                down = received(1, true), up = received(1, false) });
        }
        finally
        {
            receiver.Deactivated -= LostFocus;
            await Stop();
            rows.Add(new
            {
                trial = "Eventos de los atajos esperados en el receptor",
                inputs = arrivals.Select(item => new
                {
                    name = HotkeyRegistration.Describe(item.Key.Binding), injected = item.Key.Injected, down = item.Value
                }).ToArray(),
                notice = model.Notifications.Message
            });
        }

        bool Balanced(int code) => received(code, true) == received(code, false);

        async Task Stop()
        {
            model.MultiAction.StopAll.Execute(null);
            await Task.Delay(280);
        }

        async Task<bool> Step(string instruction, Func<bool> until, int milliseconds = 14000)
        {
            text.Text = instruction;
            await AwaitState(() => receiver.IsActive && until(), milliseconds);
            if (!receiver.IsActive)
                throw new InvalidOperationException($"El receptor perdió el foco durante «{instruction}» y detuvo la automatización.");
            return until();
        }
    }

    private static async Task AwaitState(Func<bool> predicate, int milliseconds)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!predicate() && timer.ElapsedMilliseconds < milliseconds)
            await Task.Delay(10);
    }

    private static ScreenPoint Screen(FrameworkElement element, Point point)
    {
        var target = element.PointToScreen(point);
        return new((int)target.X, (int)target.Y);
    }

    private static void Route(ShellWindow shell, InputBinding input, bool injected = false)
    {
        // Se modela un evento en la frontera del controlador sin afirmar que provenga de hardware.
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var controller = typeof(ShellWindow).GetField("session", instance)!.GetValue(shell)!;
        controller.GetType().GetMethod("Receive", instance)!.Invoke(controller,
            [new PhysicalEvent(input, Modifiers.None, true, false, Injected: injected)]);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T item) yield return item;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(parent, i))) yield return child;
    }

    private sealed class ReceiverOutput(nint receiver, WindowsCursor cursor) : IInputOutput
    {
        private readonly SendInputOutput output = new();
        private int rejected;
        public int Rejected => Volatile.Read(ref rejected);

        public void Press(InputBinding input)
        {
            if (input.Kind != InputKind.Mouse || !PointerEvidence.IsOver(receiver, cursor.Position))
            {
                Interlocked.Increment(ref rejected);
                throw new InvalidOperationException("La pulsación no tenía como destino el receptor local.");
            }
            output.Press(input);
        }

        public void Release(InputBinding input) => output.Release(input);
        public void Scroll(WheelDirection direction) => throw new NotSupportedException();
    }
}
