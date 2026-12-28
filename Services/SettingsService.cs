using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using KhmerDateTimeTray.Core;

namespace KhmerDateTimeTray.Services;

public sealed class UserSettings
{
    public CopyFormat ActiveFormat { get; set; } = CopyFormat.Full;
    public bool UseKhmerDigits { get; set; } = true;
    public string CustomTemplate { get; set; } = KhmerCalendarEngine.DefaultCustomTemplate;
}

public static class SettingsService
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KhmerDateTimeTray");

    private static readonly string SettingsFilePath = Path.Combine(SettingsDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    public static UserSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<UserSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.CustomTemplate))
                        loaded.CustomTemplate = KhmerCalendarEngine.DefaultCustomTemplate;
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back cleanly to defaults if settings file is missing or malformed
        }

        return new UserSettings();
    }

    public static void Save(UserSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Ignore disk write issues so UI never crashes
        }
    }
}
