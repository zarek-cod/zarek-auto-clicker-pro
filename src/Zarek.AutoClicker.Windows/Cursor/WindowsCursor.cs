using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Cursor;

public readonly record struct CursorRegion(int Left, int Top, int Right, int Bottom, bool Restricted)
{
    public bool Contains(ScreenPoint point) =>
        point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
}

public sealed class WindowsCursor : ICursorControl
{
    public ScreenPoint Position => Native.GetCursorPos(out var point)
        ? new(point.X, point.Y) : throw Failure("leer la posición del cursor");

    public bool Contains(ScreenPoint point) => Native.MonitorFromPoint(new(point.X, point.Y), 0) != 0;

    public CursorRegion Region
    {
        get
        {
            if (!Native.GetClipCursor(out var area))
                throw Failure("consultar la región del cursor");
            var desktop = VirtualScreen();
            return new(area.Left, area.Top, area.Right, area.Bottom,
                area.Left > desktop.Left || area.Top > desktop.Top || area.Right < desktop.Right || area.Bottom < desktop.Bottom);
        }
    }

    public static bool IsOverWindow(nint window, ScreenPoint point)
    {
        var hit = Native.WindowFromPoint(new(point.X, point.Y));
        return hit == window || hit != 0 && Native.GetAncestor(hit, 3) == window;
    }

    public void Move(ScreenPoint point)
    {
        if (!Contains(point))
            throw new InvalidOperationException($"El punto X {point.X}, Y {point.Y} está fuera de los monitores activos.");
        var region = Region;
        if (!region.Contains(point))
            throw new InvalidOperationException($"El punto X {point.X}, Y {point.Y} está fuera de la región permitida por Windows (X {region.Left} a {region.Right - 1}, Y {region.Top} a {region.Bottom - 1}).");
        if (!Native.SetCursorPos(point.X, point.Y))
            throw Failure("mover el cursor");
        var actual = Position;
        if (actual != point)
            throw new InvalidOperationException($"El cursor quedó en X {actual.X}, Y {actual.Y}. Comprueba la posición fija y la restricción actual.");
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
        if (current != VirtualScreen())
            throw new InvalidOperationException("El cursor ya tiene una restricción. Desactiva Bloquear cursor y elige un punto dentro de la región permitida.");

        var guard = CursorWatchdog.Start(point);
        try
        {
            verifySafety();
            guard.Verify();
            if (!Native.GetClipCursor(out current) || current != VirtualScreen())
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

    private static Native.Rect VirtualScreen()
    {
        var left = Native.GetSystemMetrics(76);
        var top = Native.GetSystemMetrics(77);
        return new(left, top, left + Native.GetSystemMetrics(78), top + Native.GetSystemMetrics(79));
    }

    internal static Native.Rect At(ScreenPoint point) => new(point.X, point.Y, point.X + 1, point.Y + 1);
    private static NativeOperationException Failure(string action)
    {
        var code = Marshal.GetLastWin32Error();
        return new($"Windows no pudo {action} (código {code}).", code);
    }

    internal static bool ReleaseOwned(Native.Rect rectangle)
    {
        if (!Native.GetClipCursor(out var current))
            return false;
        return current != rectangle || Native.ClipCursor(0);
    }

    private sealed class Confinement(Native.Rect rectangle, CursorWatchdog guard) : ICursorConfinement
    {
        public void Verify()
        {
            guard.Verify();
            if (!Native.GetClipCursor(out var current))
                throw Failure("verificar el bloqueo del cursor");
            if (current != rectangle)
                throw new InvalidOperationException("Windows cambió la restricción del cursor durante la automatización.");
        }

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
