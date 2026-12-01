using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;

namespace Zarek.AutoClicker.Core.Validation;

public static class AutomationRules
{
    public const long MinimumIntervalUs = 5_000;
    public const long MinimumHoldUs = 1_000;
    public const long DoubleGapUs = 25_000;
    public const long MaximumTimeUs = 365L * 24 * 60 * 60 * 1_000_000;

    public static bool TryCompose(long hours, int minutes, int seconds, int milliseconds, int microseconds, out long value)
    {
        value = 0;
        if (hours is < 0 or > 8760 || minutes is < 0 or > 59 || seconds is < 0 or > 59 ||
            milliseconds is < 0 or > 999 || microseconds is < 0 or > 999)
            return false;
        value = (((hours * 60 + minutes) * 60 + seconds) * 1000 + milliseconds) * 1000 + microseconds;
        return value <= MaximumTimeUs;
    }

    public static string? ValidateBindings(AutomationOptions options)
    {
        if (!IsValidInput(options.Output) || !IsValidInput(options.Start) || !IsValidInput(options.Stop))
            return "Hay una entrada que Windows no puede utilizar.";
        if (options.Output.Modifiers != Modifiers.None)
            return "La acción automática admite una sola tecla o botón.";
        if (options.Start.SameShortcut(options.Stop))
            return "Los atajos de inicio y detención deben ser distintos.";
        if (options.Start.SameShortcut(InputBinding.Emergency) || options.Stop.SameShortcut(InputBinding.Emergency))
            return "Ctrl + Shift + F10 está reservado para la parada de emergencia.";
        if (options.Start.IsModifier || options.Stop.IsModifier)
            return "Para un atajo, usa otra tecla junto al modificador.";
        if (options.Start.IsDiscrete && options.Repeat == RepeatMode.WhilePressed)
            return "La rueda genera pasos y requiere un atajo que no se mantenga pulsado.";
        if (options.Start.Code == 0x7B && options.Start.Kind == InputKind.Keyboard ||
            options.Stop.Code == 0x7B && options.Stop.Kind == InputKind.Keyboard)
            return "Windows reserva F12 para el depurador.";
        if (options.Output.SameControl(options.Start) || options.Output.SameControl(options.Stop) ||
            options.Output.SameControl(InputBinding.Emergency) ||
            InputBinding.ModifierFor(options.Output.Kind == InputKind.Keyboard ? options.Output.Code : 0)
            is var modifier && modifier != Modifiers.None && (modifier &
                (options.Start.Modifiers | options.Stop.Modifiers | InputBinding.Emergency.Modifiers)) != 0)
            return "La acción automática entra en conflicto con un atajo.";
        return null;
    }

    public static string? Validate(AutomationOptions options, long doubleClickWindowUs = 500_000)
    {
        var bindingError = ValidateBindings(options);
        if (bindingError is not null)
            return bindingError;
        return ValidatePlayback(new(options.Output, options.IntervalUs, options.HoldUs, options.DelayUs,
            options.LimitUs, options.DoubleClick, options.Position, options.Point, options.LockCursor,
            options.Repeat, options.Count), doubleClickWindowUs);
    }

    public static string? ValidatePlayback(ActionPlayback options, long doubleClickWindowUs)
    {
        if (options.IntervalUs is < MinimumIntervalUs or > MaximumTimeUs)
            return "El intervalo debe ser de 5 ms a 365 días.";
        if (!options.Output.IsDiscrete && options.HoldUs is < MinimumHoldUs or > MaximumTimeUs)
            return "La pulsación debe durar de 1 ms a 365 días.";
        if (options.DelayUs is < 0 or > MaximumTimeUs || options.LimitUs is < 0 or > MaximumTimeUs)
            return "El retraso y el límite deben estar entre 0 y 365 días.";
        if (!Enum.IsDefined(options.Position) || !Enum.IsDefined(options.Repeat))
            return "La posición o el modo de repetición no son válidos.";
        if (options.Repeat == RepeatMode.Count && options.Count < 1)
            return "Indica una cantidad de repeticiones mayor que cero.";
        var doubleClick = options.Output.Kind == InputKind.Mouse && options.DoubleClick;
        if (doubleClick && options.HoldUs + DoubleGapUs >= doubleClickWindowUs)
            return "Reduce la duración para respetar el tiempo de doble clic de Windows.";
        if (doubleClick && options.IntervalUs < 2 * options.HoldUs + DoubleGapUs)
            return "El intervalo debe cubrir dos pulsaciones y la pausa de 25 ms del clic doble.";
        if (!options.Output.IsDiscrete && options.IntervalUs < options.HoldUs)
            return "La duración de pulsación supera el intervalo configurado.";
        return null;
    }

    public static bool ValidPositionShortcut(InputBinding binding) =>
        binding.Kind == InputKind.Keyboard && binding.Code != 0x1B && !binding.IsModifier &&
        !binding.SameShortcut(InputBinding.Emergency) && IsValidInput(binding);

    public static bool IsValidInput(InputBinding input) =>
        (input.Modifiers & ~(Modifiers.Alt | Modifiers.Control | Modifiers.Shift | Modifiers.Windows)) == 0 &&
        input.Kind switch
        {
            InputKind.Mouse => input.Code is >= 1 and <= 5 && input.Scan == 0 && !input.Extended,
            InputKind.Wheel => input.Code is 1 or 2 && input.Scan == 0 && !input.Extended,
            InputKind.Keyboard => input.Code is >= 8 and <= 254 && input.Scan is >= 0 and <= 255 &&
                input.Code is not (0xE5 or 0xE7),
            _ => false
        };
}
