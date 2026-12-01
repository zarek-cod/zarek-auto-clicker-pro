namespace Zarek.AutoClicker.Desktop.Services.Navigation;

public enum Page { Autoclicker, MultiAction, Settings, About }

public sealed class NavigationModel : ViewModels.Observable
{
    private Page current;
    public Page Current { get => current; private set { if (current != value) { current = value; Notify(); } } }
    public ViewModels.Command Autoclicker { get; }
    public ViewModels.Command MultiAction { get; }
    public ViewModels.Command Settings { get; }
    public ViewModels.Command About { get; }

    public NavigationModel()
    {
        Autoclicker = new(() => Current = Page.Autoclicker);
        MultiAction = new(() => Current = Page.MultiAction);
        Settings = new(() => Current = Page.Settings);
        About = new(() => Current = Page.About);
    }
}
