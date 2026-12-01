using System.Text.Json;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Core.Validation.MultiAction;

namespace Zarek.AutoClicker.Storage.Settings;

public sealed class PreferencesStore(string directory)
{
    private const int Version = 4;
    private static readonly string RelativeDirectory = Path.Combine("ZAREK", "AutoClickerPro");
    private const string FileName = "preferences.json";
    private static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), RelativeDirectory);
    public PreferencesStore() : this(DefaultDirectory) { }

    public static string DisplayPath => Path.Combine("%LOCALAPPDATA%", RelativeDirectory, FileName);
    public string PathToFile { get; } = Path.Combine(directory, FileName);

    public (Preferences Value, string? Notice) Load()
    {
        if (!File.Exists(PathToFile))
            return (Product.Current.CreateDefaults(), null);

        try
        {
            var data = JsonSettingsFile.Read<StoredDocument>(PathToFile);
            if (data?.Version > Version)
                return (Product.Current.CreateDefaults(), "Hay preferencias de una versión posterior. Se conservarán hasta que las reemplaces o elimines.");
            var stored = data?.Preferences;
            if (data is null || data.Version < 1 || stored?.Automation is null ||
                AutomationRules.Validate(stored.Automation, 5_000_000) is not null)
                throw new JsonException();
            var positionShortcut = stored.PositionShortcut is { } binding && AutomationRules.ValidPositionShortcut(binding)
                ? binding : (InputBinding?)null;
            var recovered = new Preferences(stored.Automation, stored.MinimizeToTray, stored.Animations, stored.ListenWhileOpen,
                PositionShortcut: positionShortcut);
            if (stored.MultiAction.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                return (recovered, null);
            try
            {
                if (stored.MultiAction.Deserialize<MultiActionProfile>(JsonSettingsFile.Options) is { } multi &&
                    MultiActionRules.Validate(multi, stored.Automation, 5_000_000) is null)
                    return (recovered with { MultiAction = multi }, null);
            }
            catch (JsonException) { }
            try
            {
                File.Copy(PathToFile, BackupPath());
                Save(recovered);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return (recovered, "Multiacción tenía datos inválidos. Se conservaron las preferencias del Autoclicker.");
        }
        catch (JsonException)
        {
            try { File.Move(PathToFile, BackupPath()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return (Product.Current.CreateDefaults(),
                "Los datos guardados no son válidos. Se cargaron los valores iniciales.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (Product.Current.CreateDefaults(), "No se pudieron leer las preferencias locales.");
        }
    }

    public void Save(Preferences value) => JsonSettingsFile.Write(PathToFile, new Document(Version, value));

    public void Delete()
    {
        if (!Directory.Exists(directory))
            return;
        File.Delete(PathToFile);
        File.Delete(PathToFile + ".tmp");
        foreach (var backup in Directory.EnumerateFiles(directory, "preferences.invalid-*.json"))
            File.Delete(backup);
        if (!Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
    }

    private string BackupPath() => Path.Combine(directory, $"preferences.invalid-{Guid.NewGuid():N}.json");
    private sealed record Document(int Version, Preferences Preferences);
    private sealed record StoredDocument(int Version, StoredPreferences Preferences);
    private sealed record StoredPreferences(AutomationOptions Automation, bool MinimizeToTray = true,
        bool Animations = true, bool ListenWhileOpen = false, JsonElement MultiAction = default, InputBinding? PositionShortcut = null);
}
