using System.IO;
using System.Text.Json;

namespace KubaToolKit.Shared.Services;

public class StatSettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    public static string
    GetFilePath() =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "visustat.json");

    public StatSettings
    Load()
    {
        var filePath = GetFilePath();

        if (!File.Exists(filePath))
        {
            return new StatSettings();
        }

        try
        {
            var json = File.ReadAllText(filePath);

            return
                JsonSerializer.Deserialize<StatSettings>(json, SerializerOptions)
                ?? new StatSettings();
        }
        catch (Exception ex)
        {
            Logger.Error($"StatSettingsService: failed to read {filePath}.", ex);

            return new StatSettings();
        }
    }

    public void
    Save(
        StatSettings settings)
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
            Logger.Error($"StatSettingsService: failed to write {filePath}.", ex);

            throw;
        }
    }
}
