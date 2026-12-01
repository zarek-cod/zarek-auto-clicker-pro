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
        for (var i = 0; i < InternalChildren.Count; i += wide ? 2 : 1)
        {
            var left = InternalChildren[i];
            left.Measure(new Size(column, available.Height));
            var row = left.DesiredSize.Height;
            if (wide && i + 1 < InternalChildren.Count)
            {
                var right = InternalChildren[i + 1];
                right.Measure(new Size(column, available.Height));
                row = Math.Max(row, right.DesiredSize.Height);
            }
            height += row;
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size bounds)
    {
        var wide = Wide(bounds.Width);
        var column = wide ? ColumnWidth(bounds.Width) : bounds.Width;
        double y = 0;
        for (var i = 0; i < InternalChildren.Count; i += wide ? 2 : 1)
        {
            var left = InternalChildren[i];
            var height = left.DesiredSize.Height;
            left.Arrange(new Rect(0, y, column, height));
            if (wide && i + 1 < InternalChildren.Count)
            {
                var right = InternalChildren[i + 1];
                right.Arrange(new Rect(column + Gutter, y, column, right.DesiredSize.Height));
                height = Math.Max(height, right.DesiredSize.Height);
            }
            y += height;
        }
        return bounds;
    }
}
