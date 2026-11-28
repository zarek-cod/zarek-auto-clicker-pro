namespace Zarek.AutoClicker.Windows.Displays;

public enum DesktopChange { None, Unavailable, Available, ConfigurationChanged }

public static class DesktopLifecycle
{
    public static DesktopChange Interpret(int message, int detail) => (message, detail) switch
    {
        (0x02B1, 1 or 3 or 5 or 8) => DesktopChange.Available,
        (0x02B1, 2 or 4 or 6 or 7) => DesktopChange.Unavailable,
        (0x0218, 4) => DesktopChange.Unavailable,
        (0x0218, 7 or 18) => DesktopChange.Available,
        (0x007E or 0x0051, _) => DesktopChange.ConfigurationChanged,
        _ => DesktopChange.None
    };
}
