using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// One reusable, named condition on a single table -- "Contrôle sans
// infraction", "Contrôle à une date donnée"... Several bricks on the SAME
// table combine with AND into one query (see SqlQueryComposer); bricks on
// different tables can't be combined yet (no join support).
public class QueryBrickDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("table")]
    public string Table { get; set; } = "";

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "";

    // A WHERE condition fragment, e.g. "c.DATE_CTL >= DATE '{{date}}' AND
    // c.DATE_CTL < DATE '{{date}}' + 1" -- {{name}} tokens are replaced with
    // the matching Parameters entry's value at compose time.
    [JsonPropertyName("condition")]
    public string Condition { get; set; } = "";

    [JsonPropertyName("parameters")]
    public List<BrickParameterDefinition> Parameters { get; set; } = new();
}

public class BrickParameterDefinition
{
    // Matches a {{name}} token in the owning brick's Condition.
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    [JsonPropertyName("example")]
    public string Example { get; set; } = "";
}
