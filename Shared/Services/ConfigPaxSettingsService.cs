using System.IO;
using System.Text.Json;

namespace KubaToolKit.Shared.Services;

public class ConfigPaxSettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    public static string
    GetFilePath() =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "configpax.json");

    public ConfigPaxSettings
    Load()
    {
        var filePath = GetFilePath();

        if (!File.Exists(filePath))
        {
            return new ConfigPaxSettings();
        }

        try
        {
            var json = File.ReadAllText(filePath);

            return
                JsonSerializer.Deserialize<ConfigPaxSettings>(json, SerializerOptions)
                ?? new ConfigPaxSettings();
        }
        catch (Exception ex)
        {
            Logger.Error($"ConfigPaxSettingsService: failed to read {filePath}.", ex);

            return new ConfigPaxSettings();
        }
    }

    public void
    Save(
        ConfigPaxSettings settings)
    {
        var filePath = GetFilePath();

        try
        {
            var directory = Path.GetDirectoryName(filePath);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                filePath,
                JsonSerializer.Serialize(settings, SerializerOptions));
        }
        catch (Exception ex)
        {
            Logger.Error($"ConfigPaxSettingsService: failed to write {filePath}.", ex);

            throw;
        }
    }
}
