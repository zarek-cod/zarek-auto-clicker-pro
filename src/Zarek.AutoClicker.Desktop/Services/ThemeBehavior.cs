using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Zarek.AutoClicker.Desktop.Services;

internal static class ThemeBehavior
{
    public static void Install()
    {
        EventManager.RegisterClassHandler(typeof(Button), UIElement.MouseEnterEvent, new MouseEventHandler(Hover));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.MouseLeaveEvent, new MouseEventHandler(Hover));
        SystemParameters.StaticPropertyChanged += ContrastChanged;
        ApplyContrast();
    }

    private static void Hover(object sender, MouseEventArgs e)
    {
        if (sender is not Button { IsEnabled: true } button || button.Template.FindName("HoverShade", button) is not Border shade)
            return;
        var target = button.IsMouseOver ? 0.38 : 0;
        var duration = button.TryFindResource("MotionDuration") is Duration value ? value : new Duration(TimeSpan.Zero);
        shade.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(target, duration));
    }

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
            ["GlowBrush"] = System.Windows.Media.Brushes.Transparent, ["HeroPattern"] = System.Windows.Media.Brushes.Transparent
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
