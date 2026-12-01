using System.Windows.Controls;
using Zarek.AutoClicker.Desktop.Services;

namespace Zarek.AutoClicker.Desktop.Controls.PositionPicker;

public partial class PointerPositionOptions : UserControl
{
    public PointerPositionOptions()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsLoaded && IsVisible) ThemeBehavior.Enter(this); };
    }
}
