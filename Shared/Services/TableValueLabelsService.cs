using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Shared.Services;

// Same file format and role as API Client's ValueLabels.json: maps a
// decoded field's exact name to a label per raw value, shown in the
// Tables section's Cards view as "Label (value)" instead of the bare value.
public class TableValueLabelsService
{
    public static string ValueLabelsFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "table-viewer-value-labels.json");

    public string? LastError { get; private set; }

    public Dictionary<string, Dictionary<string, string>>
    Load()
    {
        LastError = null;

        var filePath = ValueLabelsFile;
        var directory = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(filePath))
        {
            try
            {
                File.WriteAllText(
                    filePath,
                    """
                    {
                      "_comment": "Maps a decoded field's exact name (as shown in the grid) to a label for its raw value, shown in Cards view as 'Label (value)'. One entry per field name, with a label per observed value. This _comment key is ignored.",
                      "Type (piece ou billets)": {
                        "0": "Coin"
                      }
                    }
                    """);
            }
            catch
            {
            }
        }

        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var json = File.ReadAllText(filePath);

            var documentOptions =
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

            if (JsonNode.Parse(json, documentOptions: documentOptions) is not JsonObject root)
            {
                LastError = "The file does not contain a valid JSON object.";

                return result;
            }

            foreach (var (field, node) in root)
            {
                if (node is not JsonObject codes)
                {
                    continue;
                }

                var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (var (code, value) in codes)
                {
                    if (value != null)
                    {
                        labels[code] = value.ToString();
                    }
                }

                result[field] = labels;
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("TableValueLabelsService: failed to load table-viewer-value-labels.json.", ex);
        }

        return result;
    }

    // Brings in a colleague's labels from an exported config bundle
    // (ConfigExportService): a field this file doesn't have yet is added
    // whole, and within a field already here, only a code it doesn't
    // already have a label for is added -- an existing label, custom or
    // seeded, is never overwritten. Returns how many labels were actually
    // added, for the import summary.
    public int
    ImportEntries(
        IReadOnlyDictionary<string, Dictionary<string, string>> incoming)
    {
        if (incoming.Count == 0)
        {
            return 0;
        }

        Load();

        var filePath = ValueLabelsFile;

        try
        {
            var documentOptions =
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

            if (JsonNode.Parse(File.ReadAllText(filePath), documentOptions: documentOptions) is not JsonObject root)
            {
                return 0;
            }

            var imported = 0;

            foreach (var (field, codes) in incoming)
            {
                if (field == "_comment")
                {
                    continue;
                }

                if (root[field] is not JsonObject existingCodes)
                {
                    existingCodes = new JsonObject();
                    root[field] = existingCodes;
                }

                foreach (var (code, label) in codes)
                {
                    if (existingCodes.ContainsKey(code))
                    {
                        continue;
                    }

                    existingCodes[code] = label;
                    imported++;
                }
            }

            if (imported > 0)
            {
                File.WriteAllText(filePath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }

            return imported;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("TableValueLabelsService: failed to import entries.", ex);

            return 0;
        }
    }
}
