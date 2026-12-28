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

    // Set once this file's entries have been reset to the current (short)
    // seed text. A file seeded before descriptions were shortened copied
    // the old, full-sentence text straight from the structural catalog it
    // was seeded from -- and since this overlay always wins over that
    // catalog's own text, fixing the catalog alone wouldn't be enough.
    // Nobody could have hand-customized this file before that shortening
    // (the ability to edit it didn't exist yet), so there's nothing of the
    // user's own to lose by resetting it once.
    private const string MigratedVerboseDescriptionsFlag = "_migratedVerboseDescriptions";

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
        string? comment = null;
        var alreadyMigrated = false;

        try
        {
            var json = File.ReadAllText(filePath);

            using var document = JsonDocument.Parse(json, DocumentOptions);

            if (document.RootElement.TryGetProperty("_comment", out var commentElement))
            {
                comment = commentElement.GetString();
            }

            alreadyMigrated = document.RootElement.TryGetProperty(MigratedVerboseDescriptionsFlag, out _);

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.NameEquals("_comment") || property.NameEquals(MigratedVerboseDescriptionsFlag))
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

            return result;
        }

        if (!alreadyMigrated && defaultTables.Count > 0)
        {
            foreach (var table in defaultTables)
            {
                if (!result.TryGetValue(table.Id, out var tableOverride))
                {
                    continue;
                }

                tableOverride.Description = table.Description;

                foreach (var column in table.Columns)
                {
                    tableOverride.Columns[column.Name] = column.Description;
                }
            }

            WriteAll(result, comment);
        }

        return result;
    }

    private static void
    WriteAll(
        Dictionary<string, LexiconTableDescriptionOverride> entries,
        string? comment)
    {
        try
        {
            var root = new JsonObject();

            if (comment != null)
            {
                root["_comment"] = comment;
            }

            root[MigratedVerboseDescriptionsFlag] = true;

            foreach (var (id, entry) in entries)
            {
                root[id] = JsonSerializer.SerializeToNode(entry, SerializerOptions);
            }

            File.WriteAllText(DescriptionsFile, root.ToJsonString(SerializerOptions));
        }
        catch (Exception ex)
        {
            Logger.Error("LexiconDescriptionsService: failed to migrate stale descriptions.", ex);
        }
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
