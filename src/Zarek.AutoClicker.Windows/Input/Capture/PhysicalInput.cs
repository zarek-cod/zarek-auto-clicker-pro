using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Input.Capture;

public readonly record struct PhysicalEvent(InputBinding Control, Modifiers Modifiers, bool Down,
    bool Repeated, ScreenPoint Point = default, bool Injected = false, uint Timestamp = 0)
{
    public InputBinding Shortcut => Control with { Modifiers = Modifiers };
}

public sealed class PhysicalInput : IDisposable
{
    private readonly HashSet<InputBinding> held = [];
    private Native.Hook? keyboardCallback, mouseCallback;
    private nint keyboard, mouse;

    public Func<PhysicalEvent, bool>? Received { get; set; }
    public Func<InputBinding, bool>? Track { get; set; }
    public Action? Failed { get; set; }
    public bool Listening => keyboard != 0 && mouse != 0;
    public bool IsDown(InputBinding input) => held.Any(input.SameControl);

    public bool Start() => Start(keyboardOnly: false);
    internal bool StartKeyboardOnly() => Start(keyboardOnly: true);

    private bool Start(bool keyboardOnly)
    {
        if (keyboardOnly ? keyboard != 0 : Listening)
            return true;
        keyboardCallback = Keyboard;
        mouseCallback = Mouse;
        var module = Native.GetModuleHandle(null);
        keyboard = Native.SetWindowsHookExW(13, keyboardCallback, module, 0);
        if (!keyboardOnly)
            mouse = Native.SetWindowsHookExW(14, mouseCallback, module, 0);
        if (keyboardOnly ? keyboard != 0 : Listening)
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
            if (Dispatch(input, down, injected: (key.Flags & 0x10) != 0, timestamp: key.Time))
                return 1;
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private nint Mouse(int code, nint message, nint data)
    {
        if (code >= 0 && (int)message is >= 0x201 and <= 0x20C)
        {
            var mouseEvent = Marshal.PtrToStructure<Native.MouseEvent>(data);
            if ((int)message == 0x20A)
            {
                var delta = unchecked((short)(mouseEvent.Data >> 16));
                if (delta != 0 && Dispatch(InputBinding.Wheel(delta > 0 ? WheelDirection.Up : WheelDirection.Down),
                    true, new(mouseEvent.Point.X, mouseEvent.Point.Y), (mouseEvent.Flags & 1) != 0, mouseEvent.Time))
                    return 1;
                return Native.CallNextHookEx(0, code, message, data);
            }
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
                new(mouseEvent.Point.X, mouseEvent.Point.Y), (mouseEvent.Flags & 1) != 0, mouseEvent.Time))
                return 1;
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private bool Dispatch(InputBinding input, bool down, ScreenPoint point = default, bool injected = false, uint timestamp = 0)
    {
        try
        {
            if (!input.IsModifier && Track?.Invoke(input) == false && (down || !held.Contains(input)))
                return false;
            var repeated = false;
            if (!injected && !input.IsDiscrete)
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
            return Received?.Invoke(new(input, modifiers, down, repeated, point, injected, timestamp)) == true;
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
