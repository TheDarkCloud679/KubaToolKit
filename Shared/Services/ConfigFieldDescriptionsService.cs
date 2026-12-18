using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Shared.Services;

// Same role as Table Viewer's own ValueLabelsService, for a config
// field's NAME instead of a decoded field's value: maps a field name
// (as shown in Config's Cards view) to a short description, shown as a
// tooltip on hover. Seeded with what the PAX project's own files
// document inline (e.g. location.xml's own parameter comments) plus a
// few confirmed ones -- meant to be extended by hand as more are known,
// not to be a complete glossary from the start.
public class ConfigFieldDescriptionsService
{
    public static string DescriptionsFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "config-field-descriptions.json");

    public string? LastError { get; private set; }

    public Dictionary<string, string>
    Load()
    {
        LastError = null;

        var filePath = DescriptionsFile;
        var directory = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(filePath))
        {
            try
            {
                File.WriteAllText(filePath, SeedContent);
            }
            catch
            {
            }
        }

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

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

            foreach (var (name, value) in root)
            {
                if (name == "_comment" || value == null)
                {
                    continue;
                }

                result[name] = value.ToString();
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ConfigFieldDescriptionsService: failed to load config-field-descriptions.json.", ex);
        }

        return result;
    }

    private const string SeedContent =
        """
        {
          "_comment": "Maps a config field's exact name (as shown in Config's Cards view) to a short description, shown as a tooltip when hovering its name. Add to this as more fields become known -- this isn't meant to be complete. This _comment key is ignored.",
          "apiInspectionEMV_URL": "Inspection URL for EMV Control",
          "LocationMode": "0 = trip, 1 = direction",
          "DynamicRestrictedTopologyCompany": "0 = disabled, 1 = enabled",
          "VehicleMandatory": "0 = optional, 1 = mandatory",
          "LineMandatory": "0 = optional, 1 = mandatory",
          "TripMandatory": "0 = optional, 1 = mandatory",
          "DirectionMandatory": "0 = optional, 1 = mandatory",
          "StopMandatory": "0 = optional, 1 = mandatory",
          "NbMinutesFirstTrip": "Number of minutes to subtract from the current time for the first displayed trip",
          "DisplayVehicleCompany": "0 = hidden, 1 = visible",
          "RestrictedVehicleCompanyList": "Company IDs separated by ;",
          "RestrictedTopologyCompanyList": "Company IDs separated by ;",
          "LineSortMode": "0 = label, 1 = id"
        }
        """;
}
