using System.Windows;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Desktop.Controls.Dialogs;

internal partial class ConfirmationDialog : Window
{
    public ConfirmationDialog(Window owner, string prompt)
    {
        Prompt = prompt;
        InitializeComponent();
        Title = Product.Current.ProductName;
        Owner = owner;
    }

    public string Prompt { get; }
    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
