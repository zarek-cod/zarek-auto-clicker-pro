using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using Zarek.AutoClicker.Windows.Displays;

namespace Zarek.AutoClicker.Desktop.Controls.PositionPicker;

internal sealed class PositionOverlay
{
    private readonly List<HwndSource> windows = [];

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
            var layer = new Grid { Focusable = false, Cursor = Cursors.Cross };
            layer.SetResourceReference(Panel.BackgroundProperty, "OverlayBrush");
            layer.SetResourceReference(TextElement.FontFamilyProperty, "BodyFont");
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
            var bounds = screen.Bounds;
            var surface = new HwndSource(new HwndSourceParameters("Mira de ZAREK", bounds.Width, bounds.Height)
            {
                PositionX = bounds.X, PositionY = bounds.Y,
                WindowStyle = OverlayPlacement.PopupStyle, ExtendedWindowStyle = OverlayPlacement.NoActivateStyle,
                UsesPerPixelOpacity = true
            });
            windows.Add(surface);
            surface.AddHook(PreventActivation);
            surface.RootVisual = layer;
            OverlayPlacement.Show(surface.Handle, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
    }

    private static nint PreventActivation(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x0021) return 0;
        handled = true;
        return 3; // WM_MOUSEACTIVATE: MA_NOACTIVATE.
    }

    public void Close()
    {
        foreach (var window in windows)
            window.Dispose();
        windows.Clear();
    }
}
