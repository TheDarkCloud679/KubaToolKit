using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Same auto-create + hand-editable pattern as the app's other Config/*.json
// label files -- keeps the lexicon's own titles/descriptions editable
// separately from its structure (Config/sql-lexicon.json), which stays
// focused on what's confirmed against the real schema. Seeded from the
// structural catalog's own built-in descriptions on first run (see
// BuildSeedContent), so that text isn't duplicated anywhere else in the
// app's own source.
public class LexiconDescriptionsService
{
    public static string DescriptionsFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "sql-lexicon-descriptions.json");

    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    private static readonly JsonDocumentOptions DocumentOptions =
        new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public string? LastError { get; private set; }

    public Dictionary<string, LexiconTableDescriptionOverride>
    Load(
        IReadOnlyList<LexiconTableEntry> defaultTables)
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
                File.WriteAllText(filePath, BuildSeedContent(defaultTables));
            }
            catch
            {
            }
        }

        var result = new Dictionary<string, LexiconTableDescriptionOverride>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var json = File.ReadAllText(filePath);

            using var document = JsonDocument.Parse(json, DocumentOptions);

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.NameEquals("_comment"))
                {
                    continue;
                }

                var entry = JsonSerializer.Deserialize<LexiconTableDescriptionOverride>(property.Value.GetRawText());

                if (entry != null)
                {
                    result[property.Name] = entry;
                }
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("LexiconDescriptionsService: failed to load sql-lexicon-descriptions.json.", ex);
        }

        return result;
    }

    private static string
    BuildSeedContent(
        IReadOnlyList<LexiconTableEntry> tables)
    {
        var root =
            new JsonObject
            {
                ["_comment"] =
                    "Titres et descriptions éditables des tables/colonnes du lexique du module SQL Builder -- "
                    + "modifiez ici sans toucher au schéma (Config/sql-lexicon.json). Cette clé _comment est ignorée."
            };

        foreach (var table in tables)
        {
            var columnsNode = new JsonObject();

            foreach (var column in table.Columns)
            {
                columnsNode[column.Name] = column.Description;
            }

            root[table.Id] =
                new JsonObject
                {
                    ["description"] = table.Description,
                    ["columns"] = columnsNode
                };
        }

        return root.ToJsonString(SerializerOptions);
    }

    // Merge-only-new, same contract as every other editable label file in
    // the app: a table's own Description already set locally is kept, and
    // within Columns, only a column name not already customized is added.
    public int
    ImportEntries(
        IReadOnlyDictionary<string, LexiconTableDescriptionOverride> incoming)
    {
        if (incoming.Count == 0)
        {
            return 0;
        }

        // Seeds the file if it doesn't exist yet -- an empty default list
        // is fine here since that only matters on a brand-new file, which
        // an import landing first would otherwise create with no content
        // to seed from anyway.
        Load(Array.Empty<LexiconTableEntry>());

        var filePath = DescriptionsFile;

        try
        {
            if (JsonNode.Parse(File.ReadAllText(filePath), documentOptions: DocumentOptions) is not JsonObject root)
            {
                return 0;
            }

            var imported = 0;

            foreach (var (tableId, overrideEntry) in incoming)
            {
                if (tableId == "_comment")
                {
                    continue;
                }

                if (root[tableId] is not JsonObject tableNode)
                {
                    tableNode = new JsonObject();
                    root[tableId] = tableNode;
                }

                var existingDescription = tableNode["description"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(existingDescription) && !string.IsNullOrWhiteSpace(overrideEntry.Description))
                {
                    tableNode["description"] = overrideEntry.Description;
                    imported++;
                }

                if (tableNode["columns"] is not JsonObject columnsNode)
                {
                    columnsNode = new JsonObject();
                    tableNode["columns"] = columnsNode;
                }

                foreach (var (columnName, columnDescription) in overrideEntry.Columns)
                {
                    if (columnsNode.ContainsKey(columnName))
                    {
                        continue;
                    }

                    columnsNode[columnName] = columnDescription;
                    imported++;
                }
            }

            if (imported > 0)
            {
                File.WriteAllText(filePath, root.ToJsonString(SerializerOptions));
            }

            return imported;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("LexiconDescriptionsService: failed to import entries.", ex);

            return 0;
        }
    }
}
