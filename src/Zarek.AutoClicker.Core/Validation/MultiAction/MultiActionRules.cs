using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;

namespace Zarek.AutoClicker.Core.Validation.MultiAction;

public static class MultiActionRules
{
    public const int MaximumActions = 50;
    public const int MaximumPulsesPerSecond = 500;
    public const int MaximumNameLength = 64;

    public static string? Validate(MultiActionProfile profile, AutomationOptions? single = null,
        long doubleClickWindowUs = 500_000)
    {
        if (profile.Actions is null || profile.Actions.Count > MaximumActions)
            return $"Multiacción admite hasta {MaximumActions} tarjetas.";
        var ids = new HashSet<Guid>();
        var shortcuts = new List<(InputBinding Input, string Owner)>();
        var outputs = new List<(InputBinding Input, string Owner)>();
        if (single is not null)
        {
            shortcuts.Add((single.Start, "Autoclicker · Iniciar"));
            shortcuts.Add((single.Stop, "Autoclicker · Detener"));
        }
        var error = AddShortcut(profile.Start, "Multiacción · Iniciar todas") ??
            AddShortcut(profile.Stop, "Multiacción · Detener todas");
        if (error is not null)
            return error;

        foreach (var action in profile.Actions)
        {
            if (action is null || action.Id == Guid.Empty || !ids.Add(action.Id))
                return "Cada acción debe tener un identificador único.";
            if (string.IsNullOrWhiteSpace(action.Name) || action.Name.Length > MaximumNameLength || action.Name.Any(char.IsControl))
                return $"Usa un nombre de 1 a {MaximumNameLength} caracteres para cada acción.";
            var label = action.Name;
            error = AddShortcut(action.Start, $"{label} · Iniciar") ?? AddShortcut(action.Stop, $"{label} · Detener");
            if (error is not null)
                return error;
            if (action.Repeat == RepeatMode.WhilePressed && (action.Start is null || action.Start.Value.IsDiscrete))
                return $"{label} necesita un atajo de inicio que se pueda mantener pulsado.";
            if (action.Output is { } entry)
            {
                if (!AutomationRules.IsValidInput(entry) || entry.Modifiers != Modifiers.None)
                    return $"La entrada de {label} no es compatible.";
                if (entry.Kind != InputKind.Mouse && action.DoubleClick ||
                    !entry.IsPointer && action.Position != PositionMode.Current ||
                    action.LockCursor && (!entry.IsPointer || action.Position != PositionMode.Fixed))
                    return $"La posición, el bloqueo o el clic doble de {label} no corresponden a su entrada.";
                if (entry.SameShortcut(InputBinding.Emergency.WithoutModifiers()))
                    return $"{label} usa una tecla reservada para la parada de emergencia.";
                var duplicate = outputs.Find(item => item.Input.SameControl(entry));
                if (duplicate.Owner is not null)
                    return $"La entrada ya está asignada a {duplicate.Owner}.";
                outputs.Add((entry, label));
            }
            var playback = action.Playback(action.Output ?? InputBinding.Key(0x41));
            error = AutomationRules.ValidatePlayback(playback, doubleClickWindowUs);
            if (error is not null)
                return $"{label}. {error}";
        }

        foreach (var item in outputs)
        {
            var modifier = item.Input.IsModifier ? InputBinding.ModifierFor(item.Input.Code) : Modifiers.None;
            var conflict = shortcuts.Find(shortcut => item.Input.SameControl(shortcut.Input) ||
                (modifier & shortcut.Input.Modifiers) != 0);
            if (conflict.Owner is not null)
                return $"La entrada de {item.Owner} coincide con el atajo de {conflict.Owner}.";
            if ((modifier & InputBinding.Emergency.Modifiers) != 0)
                return $"La entrada de {item.Owner} se usa en la parada de emergencia.";
        }
        return null;

        string? AddShortcut(InputBinding? optional, string owner)
        {
            if (optional is not { } binding)
                return null;
            if (!AutomationRules.IsValidInput(binding) || binding.IsModifier ||
                binding.Kind == InputKind.Keyboard && binding.Code == 0x7B)
                return $"El atajo de {owner} no es compatible.";
            if (binding.SameShortcut(InputBinding.Emergency))
                return $"El atajo de {owner} está reservado para la parada de emergencia.";
            if (single is not null && (binding.SameControl(single.Output) ||
                single.Output.IsModifier && (binding.Modifiers & InputBinding.ModifierFor(single.Output.Code)) != 0))
                return $"El atajo de {owner} coincide con la entrada del Autoclicker.";
            var duplicate = shortcuts.Find(item => item.Input.SameShortcut(binding));
            if (duplicate.Owner is not null)
                return $"El atajo ya está asignado a {duplicate.Owner}.";
            shortcuts.Add((binding, owner));
            return null;
        }
    }

    public static string? ValidateRun(IEnumerable<MultiActionDefinition> actions)
    {
        double rate = 0;
        ScreenPoint? lockedPoint = null;
        var definitions = actions.ToArray();
        foreach (var action in definitions)
        {
            if (!action.Enabled || action.Output is not { } output)
                return $"{action.Name} debe estar habilitada y tener una entrada.";
            rate += 1_000_000d / action.IntervalUs * (output.Kind == InputKind.Mouse && action.DoubleClick ? 2 : 1);
            if (output.IsPointer && action.LockCursor)
            {
                if (action.Position != PositionMode.Fixed || lockedPoint is { } point && point != action.Point)
                    return "Las acciones con bloqueo deben compartir una posición fija.";
                lockedPoint = action.Point;
            }
        }

        if (lockedPoint is { } location && definitions.Any(action => action.Output!.Value.IsPointer &&
            (action.Position != PositionMode.Fixed || action.Point != location)))
            return "Con bloqueo, todas las acciones de ratón de la sesión deben compartir la misma posición fija.";
        return rate > MaximumPulsesPerSecond + 0.0001
            ? $"La frecuencia combinada supera {MaximumPulsesPerSecond} pulsaciones por segundo. Aumenta los intervalos."
            : null;
    }

    public static IEnumerable<InputBinding> Shortcuts(MultiActionProfile profile)
    {
        if (profile.Start is { } start) yield return start;
        if (profile.Stop is { } stop) yield return stop;
        foreach (var action in profile.Actions)
        {
            if (action.Start is { } on) yield return on;
            if (action.Stop is { } off) yield return off;
        }
    }
}
