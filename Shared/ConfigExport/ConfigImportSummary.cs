using System.Text;

namespace KubaToolKit.Shared.ConfigExport;

// What ConfigExportService.Import actually did, for the one message box
// ConfigExportWindow shows afterwards. Everything is additive (never
// overwrites or deletes existing data) except a collection whose name
// collides with one already here, which the user is asked about by
// name as it's found -- CollectionsOverwritten counts how many of those
// they said yes to; the rest of the "skipped" counts are informational,
// not failures.
public class ConfigImportSummary
{
    public int CollectionsImported { get; set; }
    public int CollectionsOverwritten { get; set; }
    public int CollectionsSkippedExisting { get; set; }
    public int EnvironmentsImported { get; set; }
    public int EnvironmentsOverwritten { get; set; }
    public int EnvironmentsSkippedExisting { get; set; }
    public bool AtlassianBaseUrlApplied { get; set; }
    public int AtlassianFavoritesAdded { get; set; }
    public int AtlassianFiltersAdded { get; set; }
    public int WikiSectionsImported { get; set; }
    public int WikiSectionsSkippedDuplicate { get; set; }
    public int WikiImagesCopied { get; set; }
    public int IncidentsImported { get; set; }
    public int ProjectFilesImported { get; set; }
    public int ProjectFilesSkippedExisting { get; set; }
    public int ArchitectureLabelsImported { get; set; }
    public int ArchitectureEdgeOverridesImported { get; set; }
    public int TableValueLabelsImported { get; set; }
    public int ApiClientValueLabelsImported { get; set; }
    public int ConfigFieldDescriptionsImported { get; set; }
    public int LexiconDescriptionsImported { get; set; }

    public string
    ToDisplayText()
    {
        var lines = new StringBuilder();

        lines.AppendLine(
            CollectionsOverwritten > 0 || CollectionsSkippedExisting > 0
                ? $"Collections: {CollectionsImported} added, {CollectionsOverwritten} overwritten, "
                    + $"{CollectionsSkippedExisting} skipped (kept the existing one)."
                : $"Collections: {CollectionsImported} added.");

        lines.AppendLine(
            EnvironmentsOverwritten > 0 || EnvironmentsSkippedExisting > 0
                ? $"Environments: {EnvironmentsImported} added, {EnvironmentsOverwritten} filled in (existing one had no values), "
                    + $"{EnvironmentsSkippedExisting} skipped (existing one already had values)."
                : $"Environments: {EnvironmentsImported} added.");

        if (AtlassianBaseUrlApplied || AtlassianFavoritesAdded > 0 || AtlassianFiltersAdded > 0)
        {
            lines.AppendLine(
                $"Atlassian: "
                + (AtlassianBaseUrlApplied ? "site URL set, " : "")
                + $"{AtlassianFavoritesAdded} favorite space(s) added, {AtlassianFiltersAdded} saved filter(s) added.");
        }

        lines.AppendLine(
            WikiSectionsSkippedDuplicate > 0
                ? $"Wiki: {WikiSectionsImported} page(s) added ({WikiImagesCopied} image(s)), {WikiSectionsSkippedDuplicate} skipped (already present)."
                : $"Wiki: {WikiSectionsImported} page(s) added ({WikiImagesCopied} image(s)).");

        lines.AppendLine($"Incidents: {IncidentsImported} added.");

        lines.AppendLine(
            ProjectFilesSkippedExisting > 0
                ? $"Project files: {ProjectFilesImported} added, {ProjectFilesSkippedExisting} skipped (already present)."
                : $"Project files: {ProjectFilesImported} added.");

        lines.AppendLine($"Architecture labels: {ArchitectureLabelsImported} added.");
        lines.AppendLine($"Architecture edge overrides: {ArchitectureEdgeOverridesImported} added.");
        lines.AppendLine($"Table value labels: {TableValueLabelsImported} added.");
        lines.AppendLine($"API Client value labels: {ApiClientValueLabelsImported} added.");
        lines.AppendLine($"Config field descriptions: {ConfigFieldDescriptionsImported} added.");
        lines.Append($"SQL Builder lexicon descriptions: {LexiconDescriptionsImported} added.");

        return lines.ToString();
    }
}
