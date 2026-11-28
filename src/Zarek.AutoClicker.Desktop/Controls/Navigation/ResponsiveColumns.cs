using System;
using System.Windows;
using System.Windows.Controls;

namespace Zarek.AutoClicker.Desktop.Controls.Navigation;

public sealed class ResponsiveColumns : Panel
{
    private double Gutter => (double)FindResource("CardGutter");
    private bool Wide(double width) => width >= (double)FindResource("TwoColumnMin");
    private double ColumnWidth(double width) => Math.Max(0, (width - Gutter) / 2);

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 900 : available.Width;
        var wide = Wide(width);
        var column = wide ? ColumnWidth(width) : width;
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(column, available.Height));
            height = wide ? Math.Max(height, child.DesiredSize.Height) : height + child.DesiredSize.Height;
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size bounds)
    {
        var wide = Wide(bounds.Width);
        var column = wide ? ColumnWidth(bounds.Width) : bounds.Width;
        double x = 0, y = 0;
        foreach (UIElement child in InternalChildren)
        {
            var height = child.DesiredSize.Height;
            child.Arrange(new Rect(x, y, column, height));
            if (wide)
                x += column + Gutter;
            else
                y += height;
        }
        return bounds;
    }
}
