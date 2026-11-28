namespace Zarek.AutoClicker.Desktop.Services;

public sealed class Notifications : ViewModels.Observable
{
    private string? message;
    public string? Message { get => message; private set { if (message != value) { message = value; Notify(); Notify(nameof(HasMessage)); } } }
    public bool HasMessage => Message is not null;
    public ViewModels.Command Dismiss { get; }

    public Notifications() => Dismiss = new(() => Show(null));
    public void Show(string? text) => Message = text;
}
