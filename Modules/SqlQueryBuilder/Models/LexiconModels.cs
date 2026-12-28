using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// What LexiconCatalogService.Load() returns -- every confirmed table in the
// lexicon, browsable by theme (see LexiconTableEntry.Group).
public class LexiconCatalog
{
    public List<LexiconTableEntry> Tables { get; set; } = new();
}

// One table: a short business description and its columns (each
// documented -- known coded values, where confirmed, live in
// TableValueLabelsService's shared file instead, keyed "TABLE.COLUMN",
// and show as a hover tooltip).
public class LexiconTableEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("table")]
    public string Table { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    // Theme the table is grouped under in the UI (e.g. "Contrôle", "Vente").
    [JsonPropertyName("group")]
    public string Group { get; set; } = "";

    [JsonPropertyName("columns")]
    public List<LexiconColumnEntry> Columns { get; set; } = new();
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
}
