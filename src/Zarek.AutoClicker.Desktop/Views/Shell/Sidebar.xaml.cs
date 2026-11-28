using System.Windows;
using System.Windows.Controls;
using Zarek.AutoClicker.Desktop.Services;

namespace Zarek.AutoClicker.Desktop.Views.Shell;

public partial class Sidebar : UserControl
{
    public Sidebar()
    {
        InitializeComponent();
        BrandLogo.Source = Branding.Logo;
        BrandLogo.Visibility = BrandLogo.Source is null ? Visibility.Collapsed : Visibility.Visible;
        BrandFallback.Visibility = BrandLogo.Source is null ? Visibility.Visible : Visibility.Collapsed;
    }
}
