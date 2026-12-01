using System.Runtime.InteropServices;
using System.Text;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Interop;

namespace Zarek.AutoClicker.Windows.Input.Hotkeys;

public readonly record struct HotkeyProbeResult(string? Error, int? WindowsCode = null);

public sealed class HotkeyRegistration(nint window) : IDisposable
{
    public const int EmergencyId = 0x5A01;
    private const int ProbeId = 0x5A02;
    private bool probeRegistered;
    public bool EmergencyRegistered { get; private set; }
    public bool SessionNotifications { get; } = Native.WTSRegisterSessionNotification(window, 0);
    public static long DoubleClickWindowUs => Native.GetDoubleClickTime() * 1000L;

    public string? Probe(InputBinding binding) => Inspect(binding).Error;

    public HotkeyProbeResult Inspect(InputBinding binding)
    {
        if (binding.IsPointer || binding.SameShortcut(InputBinding.Emergency) && EmergencyRegistered)
            return default;
        if (ReleaseProbe() is { Error: not null } pending)
            return pending;
        if (!Register(ProbeId, binding))
        {
            var error = Marshal.GetLastWin32Error();
            return new(error == 1409 ? $"Windows tiene reservado {Describe(binding)} (código {error}). Elige otro atajo." :
                $"Windows no pudo comprobar {Describe(binding)} (código {error}).", error);
        }
        probeRegistered = true;
        return ReleaseProbe();
    }

    private HotkeyProbeResult ReleaseProbe()
    {
        if (!probeRegistered)
            return default;
        if (Native.UnregisterHotKey(window, ProbeId))
        {
            probeRegistered = false;
            return default;
        }
        var error = Marshal.GetLastWin32Error();
        if (error == 1419) // ERROR_HOTKEY_NOT_REGISTERED: la reserva ya se liberó.
        {
            probeRegistered = false;
            return default;
        }
        return new($"Windows no pudo liberar una comprobación temporal de ZAREK (código {error}).", error);
    }

    public string? ReserveEmergency()
    {
        if (EmergencyRegistered)
            return null;
        if (!Register(EmergencyId, InputBinding.Emergency))
            return $"No se pudo registrar {Describe(InputBinding.Emergency)} (Windows {Marshal.GetLastWin32Error()}).";
        EmergencyRegistered = true;
        return null;
    }

    public void ReleaseEmergency()
    {
        if (EmergencyRegistered && Native.UnregisterHotKey(window, EmergencyId))
            EmergencyRegistered = false;
    }

    private bool Register(int id, InputBinding binding) =>
        Native.RegisterHotKey(window, id, (uint)binding.Modifiers | 0x4000, (uint)binding.Code);

    public static string Describe(InputBinding binding)
    {
        var description = new List<string>(5);
        if ((binding.Modifiers & Modifiers.Control) != 0) description.Add("Ctrl");
        if ((binding.Modifiers & Modifiers.Shift) != 0) description.Add("Shift");
        if ((binding.Modifiers & Modifiers.Alt) != 0) description.Add("Alt");
        if ((binding.Modifiers & Modifiers.Windows) != 0) description.Add("Windows");
        description.Add(binding.Kind == InputKind.Wheel ? binding.Code == (int)WheelDirection.Up ? "Rueda arriba" : "Rueda abajo" :
            binding.Kind == InputKind.Mouse ? (MouseButton)binding.Code switch
        {
            MouseButton.Left => "Clic izquierdo", MouseButton.Right => "Clic derecho",
            MouseButton.Middle => "Clic central", MouseButton.X1 => "Botón lateral 1",
            MouseButton.X2 => "Botón lateral 2", _ => "Botón desconocido"
        } : KeyName(binding));
        return string.Join(" + ", description);
    }

    private static string KeyName(InputBinding binding)
    {
        if (binding.Code is >= 0x70 and <= 0x87)
            return $"F{binding.Code - 0x6F}";
        if (binding.Code is >= 0x60 and <= 0x69)
            return $"Num {binding.Code - 0x60}";
        var known = binding.Code switch
        {
            0x08 => "Retroceso", 0x09 => "Tab", 0x0D => binding.Extended ? "Intro numérico" : "Intro",
            0x1B => "Esc", 0x20 => "Espacio", 0x21 => "Re Pág", 0x22 => "Av Pág", 0x23 => "Fin",
            0x24 => "Inicio", 0x25 => "Izquierda", 0x26 => "Arriba", 0x27 => "Derecha", 0x28 => "Abajo",
            0x2C => "Impr Pant", 0x2D => "Insert", 0x2E => "Supr", 0x5B => "Windows izq.",
            0x5C => "Windows der.", 0xA0 => "Shift izq.", 0xA1 => "Shift der.", 0xA2 => "Ctrl izq.",
            0xA3 => "Ctrl der.", 0xA4 => "Alt izq.", 0xA5 => "Alt der.", 0x13 => "Pausa",
            _ => null
        };
        if (known is not null)
            return known;
        var scan = binding.Scan == 0 ? (int)Native.MapVirtualKeyW((uint)binding.Code, 0) : binding.Scan;
        var text = new StringBuilder(64);
        return Native.GetKeyNameText((scan << 16) | (binding.Extended ? 1 << 24 : 0), text, text.Capacity) > 0
            ? text.ToString() : $"Tecla 0x{binding.Code:X2}";
    }

    public void Dispose()
    {
        _ = ReleaseProbe();
        ReleaseEmergency();
        if (SessionNotifications)
            Native.WTSUnRegisterSessionNotification(window);
    }
}
