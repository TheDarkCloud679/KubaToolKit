using System.IO;
using System.Text.Encodings.Web;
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
        else
        {
            MergeNewSeedEntries(filePath);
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

    // Brings in a colleague's field descriptions from an exported config
    // bundle (ConfigExportService), the same way MergeNewSeedEntries
    // brings in the app's own new defaults: only a key this file doesn't
    // already have is added, so an existing description -- yours or a
    // seeded default -- is never overwritten. Returns how many keys were
    // actually added, for the import summary.
    public int
    ImportEntries(
        IReadOnlyDictionary<string, string> incoming)
    {
        if (incoming.Count == 0)
        {
            return 0;
        }

        Load();

        try
        {
            var documentOptions =
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

            if (JsonNode.Parse(File.ReadAllText(DescriptionsFile), documentOptions: documentOptions) is not JsonObject root)
            {
                return 0;
            }

            var imported = 0;

            foreach (var (key, value) in incoming)
            {
                if (key == "_comment" || root.ContainsKey(key))
                {
                    continue;
                }

                root[key] = value;
                imported++;
            }

            if (imported > 0)
            {
                File.WriteAllText(
                    DescriptionsFile,
                    root.ToJsonString(
                        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            }

            return imported;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ConfigFieldDescriptionsService: failed to import entries.", ex);

            return 0;
        }
    }

    // Fills in any seed entry the file doesn't already have a key for
    // (e.g. one added to a later version of this app), without ever
    // touching an existing key -- a field the user has already
    // described their own way, or deliberately emptied out, stays as
    // they left it.
    private static void
    MergeNewSeedEntries(
        string filePath)
    {
        try
        {
            var documentOptions =
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

            if (JsonNode.Parse(File.ReadAllText(filePath), documentOptions: documentOptions) is not JsonObject existingRoot)
            {
                return;
            }

            if (JsonNode.Parse(SeedContent) is not JsonObject seedRoot)
            {
                return;
            }

            var changed = false;

            foreach (var (name, value) in seedRoot)
            {
                if (name == "_comment" || existingRoot.ContainsKey(name))
                {
                    continue;
                }

                existingRoot[name] = value?.DeepClone();
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(
                    filePath,
                    existingRoot.ToJsonString(
                        new JsonSerializerOptions
                        {
                            WriteIndented = true,
                            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                        }));
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ConfigFieldDescriptionsService: failed to merge new seed entries.", ex);
        }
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
          "LineSortMode": "0 = label, 1 = id",
          "ProtocolSearch": "List of authorised CSC types (enum SC_ProtocolSearch_e)",
          "PaymentModes": "List of authorised payment methods, in rank order (PAI tables); empty = all shown",
          "PrintReceipt": "Sale receipt mode: 0 = never, 1 = always, 2 = default yes, 3 = default no, 4 = if several products in cart",
          "print_ticket_mode": "(Obsolete, unused) Ticket print mode: 0 = normal, 1 = OPOT",
          "sale_quick_sale_mode": "Directly sell a contract without going through a cart",
          "sale_wait_for_card_removal": "0 = don't wait for card removal to end sale (automatic validation), 1 = wait for card removal",
          "vpcAllowed": "Allow VPC (remote sale) when reading the card during a sale (>= KP2306)",
          "ovd_use_via": "Allow OVD (>= 2403)",
          "sale_cancel_time_inMins": "Minutes available to cancel the last sale (>= 2409)",
          "cashCollectionActivation": "Cash collection (>= 2300)",
          "treat_Cb2dSupport_As_Paper": "Lets TPVS show and sell the CB2D_SUPPORT product as a paper product (>= 2603)",
          "retailer_paperCatalog_by_profileCard": "Retailer mode with CardInfo and paper sales via profile-card buttons; no longer allows CSC sales (>= 2603, WIP, see KUBA-28102)",
          "DisplayPaperTicketWhenKubapayConnectionIsUp": "Shows the paper ticket (offline/intertic product) in the product list when the device is online (>= 2607)",
          "offlineTypeCb2d": "Chooses the CB2D offline type: \"normed\" or \"intertic\" (>= 2612)"
        }
        """;
}
