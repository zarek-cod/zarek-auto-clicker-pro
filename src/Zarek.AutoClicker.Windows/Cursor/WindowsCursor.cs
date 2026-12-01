using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Cursor;

public sealed class WindowsCursor : ICursorControl
{
    public ScreenPoint Position => Native.GetCursorPos(out var point)
        ? new(point.X, point.Y) : throw Failure("leer la posición del cursor");

    public bool Contains(ScreenPoint point) => Native.MonitorFromPoint(new(point.X, point.Y), 0) != 0;

    public static bool IsOverWindow(nint window, ScreenPoint point)
    {
        var hit = Native.WindowFromPoint(new(point.X, point.Y));
        return hit == window || hit != 0 && Native.GetAncestor(hit, 3) == window;
    }

    public void Move(ScreenPoint point)
    {
        if (!Native.SetCursorPos(point.X, point.Y) || Position != point)
            throw Failure("mover el cursor");
    }

    public static bool InputDesktopAccessible()
    {
        var desktop = Native.OpenInputDesktop(0, false, 0x0001);
        if (desktop == 0)
            return false;
        Native.CloseDesktop(desktop);
        return true;
    }

    public ICursorConfinement Confine(ScreenPoint point, Action verifySafety)
    {
        if (!Contains(point))
            throw new InvalidOperationException("La posición fija ya no está en un monitor activo.");
        if (!Native.GetClipCursor(out var current))
            throw Failure("comprobar el bloqueo del cursor");
        var left = Native.GetSystemMetrics(76);
        var top = Native.GetSystemMetrics(77);
        var virtualScreen = new Native.Rect(left, top, left + Native.GetSystemMetrics(78), top + Native.GetSystemMetrics(79));
        if (current != virtualScreen)
            throw new InvalidOperationException("El cursor ya está limitado por otra aplicación.");

        var guard = CursorWatchdog.Start(point);
        try
        {
            verifySafety();
            guard.Verify();
            if (!Native.GetClipCursor(out current) || current != virtualScreen)
                throw new InvalidOperationException("La restricción del cursor cambió durante la comprobación.");
            var rectangle = At(point);
            if (!Native.ClipCursor(ref rectangle))
                throw Failure("bloquear el cursor");
            return new Confinement(rectangle, guard);
        }
        catch
        {
            guard.Dispose();
            throw;
        }
    }

    internal static Native.Rect At(ScreenPoint point) => new(point.X, point.Y, point.X + 1, point.Y + 1);
    private static InvalidOperationException Failure(string action) =>
        new($"Windows no pudo {action} (código {Marshal.GetLastWin32Error()}).");

    internal static bool ReleaseOwned(Native.Rect rectangle)
    {
        if (!Native.GetClipCursor(out var current))
            return false;
        return current != rectangle || Native.ClipCursor(0);
    }

    private sealed class Confinement(Native.Rect rectangle, CursorWatchdog guard) : ICursorConfinement
    {
        public void Verify() => guard.Verify();

        public void Dispose()
        {
            if (ReleaseOwned(rectangle))
                guard.Dispose();
            else
            {
                guard.RequestRelease();
                throw Failure("liberar el cursor");
            }
        }
    }
}
