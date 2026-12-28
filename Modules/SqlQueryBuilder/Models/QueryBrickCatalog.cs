using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// What QueryBrickCatalogService.Load() returns -- the data types for the
// first-level picker ("Contrôle", "Session"...) plus every brick, each
// tagged with the DataType it belongs to.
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
}
