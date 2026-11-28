using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using Zarek.AutoClicker.Windows.Displays;

namespace Zarek.AutoClicker.Desktop.Controls.PositionPicker;

internal sealed class PositionOverlay
{
    private readonly List<Window> windows = [];

    public void Show(string instruction)
    {
        if (windows.Count > 0)
            return;

        foreach (var screen in Forms.Screen.AllScreens)
        {
            var text = new TextBlock { Text = instruction, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            text.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            var badge = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top };
            badge.SetResourceReference(Border.BackgroundProperty, "RaisedBrush");
            badge.SetResourceReference(Border.PaddingProperty, "CardInset");
            badge.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
            badge.SetResourceReference(Border.MarginProperty, "PageInset");
            var layer = new Grid { Background = Brushes.Transparent };
            var cursorLayer = new Canvas { IsHitTestVisible = false };
            var cross = new Path { Width = 34, Height = 34, Stretch = Stretch.Uniform, StrokeThickness = 2,
                Visibility = Visibility.Collapsed };
            cross.SetResourceReference(Path.DataProperty, "IconTarget");
            cross.SetResourceReference(Path.StrokeProperty, "CyanBrush");
            cursorLayer.Children.Add(cross);
            layer.Children.Add(cursorLayer);
            layer.Children.Add(badge);
            layer.MouseMove += (_, e) =>
            {
                var position = e.GetPosition(layer);
                var screenPosition = layer.PointToScreen(position);
                text.Text = $"{instruction}   X {(int)Math.Round(screenPosition.X)}   Y {(int)Math.Round(screenPosition.Y)}";
                Canvas.SetLeft(cross, position.X - cross.Width / 2);
                Canvas.SetTop(cross, position.Y - cross.Height / 2);
                cross.Visibility = Visibility.Visible;
            };
            layer.MouseLeave += (_, _) => cross.Visibility = Visibility.Collapsed;
            var window = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
                ShowActivated = false, ShowInTaskbar = false, Topmost = true,
                Cursor = Cursors.Cross, Content = layer, Focusable = false
            };
            window.SetResourceReference(Window.BackgroundProperty, "OverlayBrush");
            window.SetResourceReference(Window.FontFamilyProperty, "BodyFont");
            var bounds = screen.Bounds;
            windows.Add(window);
            window.SourceInitialized += (_, _) =>
                OverlayPlacement.Place(new WindowInteropHelper(window).Handle, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            window.Show();
            OverlayPlacement.Place(new WindowInteropHelper(window).Handle, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
    }

    public void Close()
    {
        foreach (var window in windows)
            window.Close();
        windows.Clear();
    }
}
