using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.AtlassianSearch.Models;

public class IncidentEntry
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Solution { get; set; } = "";
    public List<IncidentLink> Links { get; set; } = new();

    // Free-form grouping label, purely for display in the left panel's
    // list (AtlassianSearchView groups by this) -- blank means
    // uncategorized. Not a separate entity of its own: a folder exists
    // only as long as at least one incident is set to it, same
    // "no index file, just scan what's there" philosophy as the rest of
    // this storage layer.
    public string Folder { get; set; } = "";

    // Not persisted as a field of its own JSON -- it's the path of the
    // file the entry was loaded from/should be saved to, same role as
    // CollectionNode.FilePath in the API Client module.
    [JsonIgnore]
    public string? FilePath { get; set; }
}
