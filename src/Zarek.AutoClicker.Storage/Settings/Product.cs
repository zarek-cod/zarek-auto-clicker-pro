using System.Text.Json;
using Zarek.AutoClicker.Core.Models;

namespace Zarek.AutoClicker.Storage.Settings;

public sealed record BrandAssets(string Logo, string Icon, string FontFamily);
public sealed record ProductDefaults(string StartHotkey, string StopHotkey,
    long IntervalMilliseconds, string Input, string PositionMode, bool LockCursor);

public sealed record Product(string ProductName, string PublisherDisplayName, string? LegalOwner,
    int CopyrightYear, string Version, string Culture, BrandAssets Branding, ProductDefaults Defaults)
{
    public static Product Current { get; } = Load();

    public Preferences CreateDefaults() => new(new(
        InputBinding.Mouse(Enum.Parse<MouseButton>(Defaults.Input["Mouse".Length..])),
        Function(Defaults.StartHotkey), Function(Defaults.StopHotkey),
        Defaults.IntervalMilliseconds * 1_000, HoldUs: 8_000, DelayUs: 0, LimitUs: 0,
        Position: Enum.Parse<PositionMode>(Defaults.PositionMode), LockCursor: Defaults.LockCursor));

    private static InputBinding Function(string text) =>
        InputBinding.Key(0x6F + int.Parse(text.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture));

    private static Product Load()
    {
        using var stream = typeof(Product).Assembly.GetManifestResourceStream("Zarek.Product.json")
            ?? throw new InvalidOperationException("Faltan los metadatos del producto.");
        return JsonSerializer.Deserialize<Product>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Los metadatos del producto no son válidos.");
    }
}
