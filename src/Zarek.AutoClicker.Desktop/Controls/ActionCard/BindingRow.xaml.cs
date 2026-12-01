using System.Windows;
using System.Windows.Controls;
using Zarek.AutoClicker.Desktop.ViewModels.MultiAction;

namespace Zarek.AutoClicker.Desktop.Controls.ActionCard;

public partial class BindingRow : UserControl
{
    public BindingRow() => InitializeComponent();

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(BindingRow));
    public static readonly DependencyProperty SlotProperty =
        DependencyProperty.Register(nameof(Slot), typeof(BindingSlot), typeof(BindingRow));

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public BindingSlot Slot { get => (BindingSlot)GetValue(SlotProperty); set => SetValue(SlotProperty, value); }
}
