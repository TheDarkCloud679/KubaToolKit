using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// What LexiconCatalogService.Load() returns -- every confirmed table in the
// lexicon, browsable on its own and selectable (with another) to generate a
// JOIN (see JoinComposer).
public class LexiconCatalog
{
    public List<LexiconTableEntry> Tables { get; set; } = new();
}

// One table: a short business description, its columns (each documented,
// with known coded values where confirmed), and its links to other tables
// in this same lexicon.
public class LexiconTableEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("table")]
    public string Table { get; set; } = "";

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("columns")]
    public List<LexiconColumnEntry> Columns { get; set; } = new();

    // Links FROM this table TO another one in the lexicon -- by convention,
    // stored on whichever side holds the foreign key when a real one is
    // declared (e.g. T_DETAIL_CONTROLE -> T_CONTROLE), so this mirrors the
    // actual ALL_CONS_COLUMNS direction rather than an arbitrary choice.
    [JsonPropertyName("links")]
    public List<LexiconLinkEntry> Links { get; set; } = new();
}

public class LexiconColumnEntry
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    // Oracle DATA_TYPE, confirmed against ALL_TAB_COLUMNS.
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    // Known code -> label mappings -- only set where actually confirmed
    // against real data or the user's own word (e.g. PAYE), never guessed.
    [JsonPropertyName("values")]
    public List<LexiconValueEntry>? Values { get; set; }
}

public class LexiconValueEntry
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = "";

    [JsonPropertyName("label")]
    public string Label { get; set; } = "";
}

public class LexiconLinkEntry
{
    // Another LexiconTableEntry.Id in the same catalog.
    [JsonPropertyName("targetId")]
    public string TargetId { get; set; } = "";

    // A full join predicate using both tables' own aliases, e.g.
    // "d.CODE_CONTROLE = c.CODE_CONTROLE".
    [JsonPropertyName("on")]
    public string On { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    // False for a link that follows naming convention only -- no declared
    // FK found in ALL_CONS_COLUMNS for it (e.g. T_SESSION -> T_UTILISATEURS).
    [JsonPropertyName("confirmedForeignKey")]
    public bool ConfirmedForeignKey { get; set; } = true;
}
