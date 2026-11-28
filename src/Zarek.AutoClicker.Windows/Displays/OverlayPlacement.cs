using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Zarek.AutoClicker.Windows.Displays;

public static class OverlayPlacement
{
    public static void Place(nint window, int x, int y, int width, int height)
    {
        var flags = GetWindowLongPtrW(window, -20);
        SetWindowLongPtrW(window, -20, flags | 0x08000080);
        if (!SetWindowPos(window, (nint)(-1), x, y, width, height, 0x0010))
            throw new InvalidOperationException($"No se pudo colocar el selector ({Marshal.GetLastWin32Error()}).");
    }

    [DllImport("user32.dll")]
    private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")]
    private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint previous, int x, int y, int width, int height, uint flags);
}
