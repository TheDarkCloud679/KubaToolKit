using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// What QueryBrickCatalogService.Load() returns -- the data types for the
// first-level picker ("Contrôle", "Session"...), every hand-curated named
// brick tagged with the DataType it belongs to, and the raw column list per
// DataType that Load() turns into one generic "Colonne : X" filter brick per
// column (see QueryBrickCatalogService.BuildColumnBricks).
public class QueryBrickCatalog
{
    public List<DataTypeDefinition> DataTypes { get; set; } = new();

    public List<QueryBrickDefinition> Bricks { get; set; } = new();
}

public class DataTypeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    // The base table (and its alias) every brick of this DataType -- curated
    // or generated from "columns" -- shares.
    [JsonPropertyName("table")]
    public string Table { get; set; } = "";

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "";
}

// One column of a DataType's base table, as confirmed against
// ALL_TAB_COLUMNS (name + Oracle DATA_TYPE -- the latter decides how
// QueryBrickCatalogService quotes a generated filter's value).
public class TableColumnDefinition
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "";
}
