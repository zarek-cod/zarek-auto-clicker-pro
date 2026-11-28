using System;
using System.Globalization;
using Zarek.AutoClicker.Core.Validation;

namespace Zarek.AutoClicker.Desktop.ViewModels.Autoclicker;

public sealed class TimeValue : Observable
{
    private readonly string[] values = new string[5];
    private readonly Action changed;

    public TimeValue(long microseconds, Action changed)
    {
        this.changed = changed;
        values[0] = Invariant(microseconds / 3_600_000_000);
        values[1] = Invariant(microseconds / 60_000_000 % 60);
        values[2] = Invariant(microseconds / 1_000_000 % 60);
        values[3] = Invariant(microseconds / 1_000 % 1000);
        values[4] = Invariant(microseconds % 1000);
    }

    private static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);
    public string Hours { get => values[0]; set => Set(0, value); }
    public string Minutes { get => values[1]; set => Set(1, value); }
    public string Seconds { get => values[2]; set => Set(2, value); }
    public string Milliseconds { get => values[3]; set => Set(3, value); }
    public string Microseconds { get => values[4]; set => Set(4, value); }

    public bool TryGet(out long result)
    {
        result = 0;
        if (!Parse(values[0], out var hours) || !Parse(values[1], out var minutes) ||
            !Parse(values[2], out var seconds) || !Parse(values[3], out var milliseconds) ||
            !Parse(values[4], out var microseconds))
            return false;
        return AutomationRules.TryCompose(hours, minutes, seconds, milliseconds, microseconds, out result);
    }

    private static bool Parse(string value, out int number) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private void Set(int index, string value, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        if (values[index] == value)
            return;
        values[index] = value;
        Notify(property);
        changed();
    }
}
