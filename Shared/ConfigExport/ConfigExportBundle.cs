using KubaToolKit.Modules.AtlassianSearch.Models;
using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Modules.Wiki.Models;
using KubaToolKit.Shared.Services;
using System.Text.Json.Nodes;

namespace KubaToolKit.Shared.ConfigExport;

// Everything ConfigExportService bundles into one importable file. Kept as
// plain data (no behavior) so it round-trips through System.Text.Json
// without surprises -- ConfigExportService owns what goes in/out of each
// field.
public class ConfigExportBundle
{
    public int FormatVersion { get; set; } = 1;
    public string ExportedAtUtc { get; set; } = "";
    public string ExportedByAppVersion { get; set; } = "";

    public List<ExportedJsonFile> Collections { get; set; } = new();

    // Includes the environments' real variable values (API keys, tokens,
    // passwords) -- the exported file is a genuine secret and should be
    // handled as carefully as the credentials it carries.
    public List<ExportedJsonFile> Environments { get; set; } = new();

    // Deliberately excludes AtlassianSettings.Email/ApiToken -- those are
    // one person's own Atlassian credentials, never meant to leave this
    // machine (same rule AtlassianSettingsService already documents).
    public string AtlassianBaseUrl { get; set; } = "";
    public List<string> AtlassianFavoriteConfluenceSpaceKeys { get; set; } = new();
    public List<SavedJiraStatsFilter> AtlassianSavedJiraStatsFilters { get; set; } = new();

    public List<WikiSection> WikiSections { get; set; } = new();

    // Keyed by the file name WikiSection.ImageFileNames references, so the
    // whole Wiki (text and images) travels in this one file instead of
    // needing the images folder copied alongside it separately.
    public Dictionary<string, string> WikiImagesBase64 { get; set; } = new();

    public List<IncidentEntry> Incidents { get; set; } = new();

    // The Architecture module's card/arrow/panel labels file, in full
    // (seeded defaults included, not just what was hand-edited) -- a
    // colleague's import only adds a key they don't already have, so
    // re-importing identical defaults is a harmless no-op.
    public Dictionary<string, string> ArchitectureLabels { get; set; } = new();

    // Where the user has dragged an Architecture edge's endpoint to, keyed
    // the same way ArchitectureEdgeOverridesService itself keys them
    // ("{viewKey}|{from}->{to}"). Unlike ArchitectureLabels above, this
    // file has no seed content -- it's empty on a fresh install, only ever
    // written by a drag -- so there's nothing to merge defaults against,
    // just whatever the exporting machine's own overrides are.
    public Dictionary<string, ArchEdgeOverride> ArchitectureEdgeOverrides { get; set; } = new();

    // Table Viewer's and API Client's own "map a decoded field's value to
    // a label" files -- same shape and same merge rule as
    // ArchitectureLabels, just keyed field -> {raw value -> label}
    // instead of a flat id -> text.
    public Dictionary<string, Dictionary<string, string>> TableValueLabels { get; set; } = new();
    public Dictionary<string, Dictionary<string, string>> ApiClientValueLabels { get; set; } = new();

    // Interpreter's config-field-name -> tooltip description file, same
    // flat shape and merge rule as ArchitectureLabels.
    public Dictionary<string, string> ConfigFieldDescriptions { get; set; } = new();

    // SQL Builder's own lexicon titles/descriptions, keyed by table id --
    // same merge rule as ArchitectureLabels (a table's Description, or one
    // of its Columns entries, already set locally is never overwritten).
    public Dictionary<string, LexiconTableDescriptionOverride> LexiconDescriptions { get; set; } = new();

    // Each project's whole Config/ProjectFiles/{key} folder -- its
    // project-info.json, plus anything dropped in by hand (schemas,
    // configs, a FileZilla key file...). This can carry whatever sensitive
    // content someone put in that folder, same as Team Sharing's live sync
    // used to expose.
    public List<ExportedProjectFolder> ProjectFolders { get; set; } = new();
}

// One project's files folder, carried as relative-path -> base64 content
// pairs so the whole tree (arbitrary subfolders, binary files included)
// round-trips without needing a type per possible file kind.
public class ExportedProjectFolder
{
    public string FolderName { get; set; } = "";
    public Dictionary<string, string> FilesBase64 { get; set; } = new();
}

// One collection or environment file, carried through verbatim (as a
// JsonNode) rather than round-tripped through a strongly-typed model --
// anything a Postman-format file happens to contain survives the trip
// unchanged, the same way CollectionStorageService's own save path leaves
// fields it doesn't know about alone.
public class ExportedJsonFile
{
    public string FileName { get; set; } = "";
    public JsonNode? Content { get; set; }
}
