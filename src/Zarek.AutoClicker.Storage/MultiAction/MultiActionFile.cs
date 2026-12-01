using System.Text.Json;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation.MultiAction;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Storage.MultiAction;

public static class MultiActionFile
{
    private const string Format = "zarek-multi-action";

    public static MultiActionProfile Import(string path, AutomationOptions single, long doubleClickWindowUs)
    {
        var data = JsonSettingsFile.Read<Document>(path);
        if (data is not { Format: Format, Version: 1, Profile: not null })
            throw new JsonException("El archivo no corresponde a una configuración de Multiacción compatible.");
        if (MultiActionRules.Validate(data.Profile, single, doubleClickWindowUs) is { } error)
            throw new JsonException(error);
        return data.Profile;
    }

    public static void Export(string path, MultiActionProfile profile, AutomationOptions single, long doubleClickWindowUs)
    {
        if (MultiActionRules.Validate(profile, single, doubleClickWindowUs) is { } error)
            throw new JsonException(error);
        JsonSettingsFile.Write(path, new Document(Format, 1, profile));
    }

    private sealed record Document(string Format, int Version, MultiActionProfile Profile);
}
