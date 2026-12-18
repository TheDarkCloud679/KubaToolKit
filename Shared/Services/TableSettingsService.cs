using System.IO;
using System.Text.Json;

namespace KubaToolKit.Shared.Services;

public class TableSettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    public static string
    GetFilePath() =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "table-viewer.json");

    public TableSettings
    Load()
    {
        var filePath = GetFilePath();

        if (!File.Exists(filePath))
        {
            return new TableSettings();
        }

        try
        {
            var json = File.ReadAllText(filePath);

            return
                JsonSerializer.Deserialize<TableSettings>(json, SerializerOptions)
                ?? new TableSettings();
        }
        catch (Exception ex)
        {
            Logger.Error($"TableSettingsService: failed to read {filePath}.", ex);

            return new TableSettings();
        }
    }

    public void
    Save(
        TableSettings settings)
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
            Logger.Error($"TableSettingsService: failed to write {filePath}.", ex);

            throw;
        }
    }
}
