using System.Runtime.InteropServices;

namespace Zarek.AutoClicker.Windows.Displays;

public static class OverlayPlacement
{
    public const int PopupStyle = unchecked((int)0x80000000);
    public const int NoActivateStyle = 0x08000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW.

    public static void Show(nint window, int x, int y, int width, int height)
    {
        const uint showWithoutActivation = 0x0010 | 0x0040;
        if (!SetWindowPos(window, (nint)(-1), x, y, width, height, showWithoutActivation))
            throw new InvalidOperationException($"No se pudo mostrar el selector ({Marshal.GetLastWin32Error()}).");
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint previous, int x, int y, int width, int height, uint flags);
}
