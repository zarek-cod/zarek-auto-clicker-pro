using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Windows.Input.Capture;

namespace Zarek.AutoClicker.Windows.Input.Hotkeys;

/// <summary>Correlaciona dos señales Win32 en el mismo hilo. Solo el hook acredita una emergencia física.</summary>
public sealed class EmergencySignal
{
    private readonly HashSet<InputBinding> syntheticModifiers = [];
    private uint? accountedTick;

    public StopReason Observe(PhysicalEvent value)
    {
        if (value.Control.IsModifier && value.Injected)
        {
            if (value.Down)
                syntheticModifiers.Add(value.Control);
            else
                syntheticModifiers.Remove(value.Control);
        }
        if (!value.Down || !value.Control.SameControl(InputBinding.Emergency))
            return StopReason.None;

        var physicalChord = !value.Injected && value.Modifiers == InputBinding.Emergency.Modifiers;
        // Un evento inyectado solo puede explicar su propia notificación, una sola vez.
        // No se utiliza como prueba de que la supervisión siga disponible.
        accountedTick = physicalChord || value.Injected || syntheticModifiers.Count != 0 ? value.Timestamp : null;
        return physicalChord && !value.Repeated ? StopReason.Emergency : StopReason.None;
    }

    public StopReason OnRegisteredMessage(uint timestamp)
    {
        var accounted = accountedTick == timestamp;
        accountedTick = null;
        return accounted ? StopReason.None : StopReason.Safety;
    }
}
