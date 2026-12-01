using System.Runtime.InteropServices;

namespace Zarek.AutoClicker.Windows.Displays;

public static class OverlayPlacement
{
    public static void Place(nint window, int x, int y, int width, int height)
    {
        const nint noActivateToolWindow = 0x08000080;
        Marshal.SetLastPInvokeError(0);
        var flags = GetWindowLongPtrW(window, -20);
        if (flags == 0 && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException($"No se pudo leer el estilo del selector ({Marshal.GetLastPInvokeError()}).");
        Marshal.SetLastPInvokeError(0);
        if (SetWindowLongPtrW(window, -20, flags | noActivateToolWindow) == 0 && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException($"No se pudo proteger el foco del selector ({Marshal.GetLastPInvokeError()}).");
        if (!SetWindowPos(window, (nint)(-1), x, y, width, height, 0x0010))
            throw new InvalidOperationException($"No se pudo colocar el selector ({Marshal.GetLastWin32Error()}).");
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint previous, int x, int y, int width, int height, uint flags);
}
