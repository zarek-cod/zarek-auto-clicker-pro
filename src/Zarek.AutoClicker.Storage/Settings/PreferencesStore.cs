using System.Text.Json;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Validation;

namespace Zarek.AutoClicker.Storage.Settings;

public sealed class PreferencesStore(string directory)
{
    private const int Version = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { WriteIndented = true };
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
            var data = JsonSerializer.Deserialize<Document>(File.ReadAllText(PathToFile), Json);
            if (data?.Version > Version)
                return (Product.Current.CreateDefaults(), "Hay preferencias de una versión posterior. Se conservarán hasta que las reemplaces o elimines.");
            if (data is null || data.Version < 1 || data.Preferences?.Automation is null ||
                AutomationRules.Validate(data.Preferences.Automation, 5_000_000) is not null)
                throw new JsonException();
            return (data.Preferences, null);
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

    public void Save(Preferences value)
    {
        Directory.CreateDirectory(directory);
        var temporary = PathToFile + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new Document(Version, value), Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, PathToFile, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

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
}
