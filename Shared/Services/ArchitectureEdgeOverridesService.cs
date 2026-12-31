using System.IO;
using System.Text.Json;

namespace KubaToolKit.Shared.Services;

// Which side of a node's box an edge endpoint is anchored to -- needed
// alongside the raw point so a dragged endpoint can be re-routed with the
// right exit/entry direction (the segment touching a node must leave it
// perpendicular to whichever side it's on).
public enum ArchEdgeSide
{
    Left,
    Right,
    Top,
    Bottom
}

// One endpoint's overridden anchor: where on the node's perimeter the user
// dropped it, snapped there by ArchitectureView's drag handling.
public sealed class ArchEdgeAnchor
{
    public required ArchEdgeSide Side { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
}

// Both ends of one edge, once the user has dragged at least one endpoint.
// Both are always populated together (see ArchitectureView) so the router
// never has to guess at an untouched end's side from the original
// hardcoded Points.
public sealed class ArchEdgeOverride
{
    public required ArchEdgeAnchor From { get; init; }
    public required ArchEdgeAnchor To { get; init; }

    // Only ever set for a PinLabel edge whose attached card has been
    // dragged: a pinned label's position is an absolute point, independent
    // of the edge's own path, so it doesn't otherwise move when a card
    // drag re-anchors that path -- translating it here keeps it where it
    // sat relative to the card that moved, instead of looking detached
    // from the line it annotates. Null for every other edge.
    public double? LabelX { get; init; }
    public double? LabelY { get; init; }
}

// Persists edge-endpoint drags from the Architecture module's diagram
// editor (right-click-and-drag an arrow's extremity to re-anchor it on a
// different side of its node) so a crossing-arrows fix survives an app
// restart. Keyed "{viewKey}|{from}->{to}" since the same short edge id
// pair could in principle recur across different views. Unlike
// ArchitectureCardLabelsService's labels file (hand-edited by the team,
// seeded from code), this file is written by the app itself the moment a
// user commits a drag -- there's no seed content, an absent key simply
// means "use the diagram's own hardcoded Points".
public class ArchitectureEdgeOverridesService
{
    public static string OverridesFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "architecture-edge-overrides.json");

    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    public string? LastError { get; private set; }

    public Dictionary<string, ArchEdgeOverride> Load()
    {
        LastError = null;

        var filePath = OverridesFile;

        if (!File.Exists(filePath))
        {
            return new Dictionary<string, ArchEdgeOverride>(StringComparer.Ordinal);
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var result = JsonSerializer.Deserialize<Dictionary<string, ArchEdgeOverride>>(json, SerializerOptions);

            return result ?? new Dictionary<string, ArchEdgeOverride>(StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ArchitectureEdgeOverridesService: failed to load architecture-edge-overrides.json.", ex);

            return new Dictionary<string, ArchEdgeOverride>(StringComparer.Ordinal);
        }
    }

    // Read-modify-write: loads the current file fresh (rather than trusting
    // a possibly-stale in-memory copy), sets this one key, saves the whole
    // file back. Drags are rare, user-paced events, so this isn't a
    // meaningful cost, and it keeps two overrides committed back-to-back
    // from racing each other's writes.
    public void SetOverride(
        string key,
        ArchEdgeOverride value)
    {
        var current = Load();

        current[key] = value;

        var directory = Path.GetDirectoryName(OverridesFile);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        try
        {
            File.WriteAllText(OverridesFile, JsonSerializer.Serialize(current, SerializerOptions));
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ArchitectureEdgeOverridesService: failed to save architecture-edge-overrides.json.", ex);
        }
    }

    // Brings in a colleague's edge drags from an exported config bundle
    // (ConfigExportService): a key this file doesn't already have is
    // added, so a locally-dragged arrow's own override is never
    // overwritten by an import. Returns how many were actually added, for
    // the import summary.
    public int
    ImportEntries(
        IReadOnlyDictionary<string, ArchEdgeOverride> incoming)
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
            var directory = Path.GetDirectoryName(OverridesFile);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            try
            {
                File.WriteAllText(OverridesFile, JsonSerializer.Serialize(current, SerializerOptions));
            }
            catch (Exception ex)
            {
                LastError = ex.Message;

                Logger.Error("ArchitectureEdgeOverridesService: failed to import entries.", ex);

                return 0;
            }
        }

        return imported;
    }
}
