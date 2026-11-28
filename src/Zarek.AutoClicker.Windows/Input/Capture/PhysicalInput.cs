using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Input.Capture;

public readonly record struct PhysicalEvent(InputBinding Control, Modifiers Modifiers, bool Down,
    bool Repeated, ScreenPoint Point = default, bool Injected = false)
{
    public InputBinding Shortcut => Control with { Modifiers = Modifiers };
}

public sealed class PhysicalInput : IDisposable
{
    private readonly HashSet<InputBinding> held = [];
    private Native.Hook? keyboardCallback, mouseCallback;
    private nint keyboard, mouse;

    public Func<PhysicalEvent, bool>? Received { get; set; }
    public Action? Failed { get; set; }
    public bool Listening => keyboard != 0 && mouse != 0;
    public bool IsDown(InputBinding input) => held.Contains(input);

    public bool Start()
    {
        if (Listening)
            return true;
        keyboardCallback = Keyboard;
        mouseCallback = Mouse;
        var module = Native.GetModuleHandle(null);
        keyboard = Native.SetWindowsHookExW(13, keyboardCallback, module, 0);
        mouse = Native.SetWindowsHookExW(14, mouseCallback, module, 0);
        if (Listening)
            return true;
        Dispose();
        return false;
    }

    private nint Keyboard(int code, nint message, nint data)
    {
        if (code >= 0)
        {
            var key = Marshal.PtrToStructure<Native.KeyEvent>(data);
            var down = (key.Flags & 0x80) == 0;
            var input = InputBinding.Key((int)key.VirtualKey, (int)key.Scan, (key.Flags & 1) != 0);
            if (Dispatch(input, down, injected: (key.Flags & 0x10) != 0))
                return 1;
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private nint Mouse(int code, nint message, nint data)
    {
        if (code >= 0 && (int)message is >= 0x201 and <= 0x20C)
        {
            var mouseEvent = Marshal.PtrToStructure<Native.MouseEvent>(data);
            var button = (int)message switch
            {
                0x201 or 0x202 => MouseButton.Left,
                0x204 or 0x205 => MouseButton.Right,
                0x207 or 0x208 => MouseButton.Middle,
                0x20B or 0x20C when mouseEvent.Data >> 16 == 1 => MouseButton.X1,
                0x20B or 0x20C when mouseEvent.Data >> 16 == 2 => MouseButton.X2,
                _ => (MouseButton)0
            };
            if (button != 0 && Dispatch(InputBinding.Mouse(button), (int)message is 0x201 or 0x204 or 0x207 or 0x20B,
                new(mouseEvent.Point.X, mouseEvent.Point.Y), (mouseEvent.Flags & 1) != 0))
                return 1;
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private bool Dispatch(InputBinding input, bool down, ScreenPoint point = default, bool injected = false)
    {
        try
        {
            var repeated = false;
            if (!injected)
            {
                if (down)
                    repeated = !held.Add(input);
                else
                    held.Remove(input);
            }

            var modifiers = Modifiers.None;
            foreach (var key in held)
                if (key.IsModifier)
                    modifiers |= InputBinding.ModifierFor(key.Code);
            return Received?.Invoke(new(input, modifiers, down, repeated, point, injected)) == true;
        }
        catch
        {
            Failed?.Invoke();
            return false;
        }
    }

    public void Dispose()
    {
        if (keyboard != 0)
            Native.UnhookWindowsHookEx(keyboard);
        if (mouse != 0)
            Native.UnhookWindowsHookEx(mouse);
        keyboard = mouse = 0;
        held.Clear();
    }
}
