using System.IO;
using System.Text.Json;

namespace KubaToolKit.Shared.Services;

// One node's overridden position, in the same canvas coordinates as
// ArchNode.X/Y -- width/height stay as declared in the diagram's own data,
// only the top-left corner moves.
public sealed class ArchNodePosition
{
    public required double X { get; init; }
    public required double Y { get; init; }
}

// Persists card drags from the Architecture module's diagram editor (drag
// a card anywhere on the free-mode canvas) so a rearranged layout survives
// an app restart, the same way ArchitectureEdgeOverridesService persists a
// dragged arrow endpoint. Keyed "{viewKey}|{nodeId}" -- simpler than the
// edge overrides' key since a node id alone is already unique within its
// view. No seed content: an absent key just means "use the diagram's own
// hardcoded X/Y".
public class ArchitectureNodePositionsService
{
    public static string PositionsFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "architecture-node-positions.json");

    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    public string? LastError { get; private set; }

    public Dictionary<string, ArchNodePosition> Load()
    {
        LastError = null;

        var filePath = PositionsFile;

        if (!File.Exists(filePath))
        {
            return new Dictionary<string, ArchNodePosition>(StringComparer.Ordinal);
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var result = JsonSerializer.Deserialize<Dictionary<string, ArchNodePosition>>(json, SerializerOptions);

            return result ?? new Dictionary<string, ArchNodePosition>(StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ArchitectureNodePositionsService: failed to load architecture-node-positions.json.", ex);

            return new Dictionary<string, ArchNodePosition>(StringComparer.Ordinal);
        }
    }

    // Read-modify-write: loads the current file fresh (rather than trusting
    // a possibly-stale in-memory copy), sets this one key, saves the whole
    // file back. Drags are rare, user-paced events, so this isn't a
    // meaningful cost, and it keeps two overrides committed back-to-back
    // from racing each other's writes.
    public void SetPosition(
        string key,
        ArchNodePosition value)
    {
        var current = Load();

        current[key] = value;

        var directory = Path.GetDirectoryName(PositionsFile);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        try
        {
            File.WriteAllText(PositionsFile, JsonSerializer.Serialize(current, SerializerOptions));
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ArchitectureNodePositionsService: failed to save architecture-node-positions.json.", ex);
        }
    }

    // Brings in a colleague's card drags from an exported config bundle
    // (ConfigExportService): a key this file doesn't already have is
    // added, so a locally-dragged card's own position is never overwritten
    // by an import. Returns how many were actually added, for the import
    // summary.
    public int
    ImportEntries(
        IReadOnlyDictionary<string, ArchNodePosition> incoming)
    {
        if (incoming.Count == 0)
        {
            return 0;
        }

        var current = Load();
        var imported = 0;

        foreach (var (key, value) in incoming)
        {
            if (current.ContainsKey(key))
            {
                continue;
            }

            current[key] = value;
            imported++;
        }

        if (imported > 0)
        {
            var directory = Path.GetDirectoryName(PositionsFile);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            try
            {
                File.WriteAllText(PositionsFile, JsonSerializer.Serialize(current, SerializerOptions));
            }
            catch (Exception ex)
            {
                LastError = ex.Message;

                Logger.Error("ArchitectureNodePositionsService: failed to import entries.", ex);

                return 0;
            }
        }

        return imported;
    }
}
