using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Zarek.AutoClicker.Desktop.Services;

internal static class ThemeBehavior
{
    public static readonly DependencyProperty SelectedProperty =
        DependencyProperty.RegisterAttached("Selected", typeof(bool), typeof(ThemeBehavior));
    public static bool GetSelected(DependencyObject target) => (bool)target.GetValue(SelectedProperty);
    public static void SetSelected(DependencyObject target, bool value) => target.SetValue(SelectedProperty, value);

    public static void Install()
    {
        EventManager.RegisterClassHandler(typeof(Button), UIElement.MouseEnterEvent, new MouseEventHandler(Hover));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.MouseLeaveEvent, new MouseEventHandler(Hover));
        EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.CheckedEvent, new RoutedEventHandler(Switch));
        EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.UncheckedEvent, new RoutedEventHandler(Switch));
        SystemParameters.StaticPropertyChanged += ContrastChanged;
        ApplyContrast();
    }

    private static void Hover(object sender, MouseEventArgs e)
    {
        if (sender is not Button { IsEnabled: true } button || button.Template.FindName("HoverShade", button) is not Border shade)
            return;
        var target = button.IsMouseOver ? 0.38 : 0;
        shade.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(target, Motion(button)));
    }

    public static void Enter(FrameworkElement element)
    {
        var duration = Motion(element);
        if (duration.TimeSpan == TimeSpan.Zero)
            return;
        element.BeginAnimation(UIElement.OpacityProperty, Transition(0.72, 1, duration));
        Slide(element, 0, 4, duration);
    }

    private static void Switch(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { IsLoaded: true } box && box.Template.FindName("Knob", box) is UIElement knob)
        {
            var duration = Motion(box);
            if (duration.TimeSpan > TimeSpan.Zero)
                Slide(knob, box.IsChecked == true ? -16 : 16, 0, duration);
        }
    }

    private static void Slide(UIElement element, double x, double y, Duration duration)
    {
        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } transform)
            element.RenderTransform = transform = new TranslateTransform();
        transform.BeginAnimation(TranslateTransform.XProperty, Transition(x, 0, duration));
        transform.BeginAnimation(TranslateTransform.YProperty, Transition(y, 0, duration));
    }

    private static DoubleAnimation Transition(double from, double to, Duration duration) =>
        new(from, to, duration) { FillBehavior = FillBehavior.Stop };

    private static Duration Motion(FrameworkElement element) =>
        !SystemParameters.HighContrast && SystemParameters.ClientAreaAnimation &&
        element.TryFindResource("MotionDuration") is Duration value ? value : new Duration(TimeSpan.Zero);

    private static void ContrastChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
            ApplyContrast();
    }

    private static void ApplyContrast()
    {
        var map = new Dictionary<string, object>
        {
            ["BaseBrush"] = SystemColors.WindowBrush, ["GraphiteBrush"] = SystemColors.WindowBrush,
            ["RaisedBrush"] = SystemColors.ControlBrush, ["HeroBrush"] = SystemColors.WindowBrush,
            ["PrimaryBrush"] = SystemColors.WindowTextBrush, ["SecondaryBrush"] = SystemColors.WindowTextBrush,
            ["BorderBrush"] = SystemColors.WindowTextBrush, ["InkBrush"] = SystemColors.HighlightTextBrush,
            ["ElectricBrush"] = SystemColors.HighlightBrush, ["BlueBrush"] = SystemColors.HighlightBrush,
            ["CyanBrush"] = SystemColors.HotTrackBrush, ["VioletBrush"] = SystemColors.HotTrackBrush,
            ["GreenBrush"] = SystemColors.WindowTextBrush, ["RedBrush"] = SystemColors.WindowTextBrush,
            ["GlowBrush"] = Brushes.Transparent, ["HeroPattern"] = Brushes.Transparent, ["HeroMarker"] = Brushes.Transparent,
            ["SelectedBrush"] = SystemColors.ControlBrush, ["BrightBlueBrush"] = SystemColors.HighlightBrush
        };
        foreach (var pair in map)
        {
            if (SystemParameters.HighContrast)
                Application.Current.Resources[pair.Key] = pair.Value;
            else
                Application.Current.Resources.Remove(pair.Key);
        }
    }
}
