using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Contracts;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Input.Injection;

public sealed class SendInputOutput : IInputOutput
{
    private static readonly int InputSize = Marshal.SizeOf<Native.Input>();

    public void Scroll(WheelDirection direction)
    {
        var delta = direction switch
        {
            WheelDirection.Up => 120,
            WheelDirection.Down => -120,
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        var input = new Native.Input { Data = new() { Mouse = new() { Flags = 0x0800, Data = unchecked((uint)delta) } } };
        Send(ref input, "desplazamiento de la rueda");
    }
    public void Press(InputBinding input)
    {
        var stateKey = input.Kind == InputKind.Keyboard ? input.Code : (MouseButton)input.Code switch
        {
            MouseButton.Left => 0x01, MouseButton.Right => 0x02, MouseButton.Middle => 0x04,
            MouseButton.X1 => 0x05, MouseButton.X2 => 0x06, _ => 0
        };
        if ((Native.GetAsyncKeyState(stateKey) & 0x8000) != 0)
            throw new InvalidOperationException("La entrada automática ya está pulsada. Suéltala antes de iniciar.");
        Send(input, false);
    }

    public void Release(InputBinding input)
    {
        try { Send(input, true); }
        catch (InvalidOperationException) { Send(input, true); }
    }

    private static void Send(InputBinding binding, bool up)
    {
        var input = binding.Kind == InputKind.Mouse ? Mouse(binding, up) : Keyboard(binding, up);
        Send(ref input, up ? "liberación" : "pulsación");
    }

    private static void Send(ref Native.Input input, string action)
    {
        if (Native.SendInput(1, ref input, InputSize) == 1)
            return;
        throw new InvalidOperationException(
            $"Windows rechazó la entrada ({action}, código {Marshal.GetLastWin32Error()}). Comprueba los permisos del destino.");
    }

    private static Native.Input Keyboard(InputBinding binding, bool up)
    {
        var scan = binding.Scan;
        var byScan = scan is > 0 and < 0x80 && binding.Code is not (0x13 or 0x2C);
        return new()
        {
            Type = 1,
            Data = new()
            {
                Key = new()
                {
                    Key = byScan ? (ushort)0 : (ushort)binding.Code,
                    Scan = byScan ? (ushort)scan : (ushort)0,
                    Flags = (up ? 2u : 0u) | (binding.Extended ? 1u : 0u) | (byScan ? 8u : 0u)
                }
            }
        };
    }

    private static Native.Input Mouse(InputBinding binding, bool up)
    {
        var (down, release, data) = (MouseButton)binding.Code switch
        {
            MouseButton.Left => (0x0002u, 0x0004u, 0u),
            MouseButton.Right => (0x0008u, 0x0010u, 0u),
            MouseButton.Middle => (0x0020u, 0x0040u, 0u),
            MouseButton.X1 => (0x0080u, 0x0100u, 1u),
            MouseButton.X2 => (0x0080u, 0x0100u, 2u),
            _ => throw new ArgumentOutOfRangeException(nameof(binding))
        };
        return new() { Data = new() { Mouse = new() { Flags = up ? release : down, Data = data } } };
    }
}
