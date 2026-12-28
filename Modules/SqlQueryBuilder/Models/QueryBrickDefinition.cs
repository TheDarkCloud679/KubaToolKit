using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// One reusable, named condition on a single base table -- "Contrôle sans
// infraction", "Contrôle à une date donnée"... Grouped under a DataType
// ("controle", "session"...) for the two-level picker. Several bricks on the
// SAME base table (and alias) combine with AND into one query (see
// SqlQueryComposer); a brick may also declare one Join to bring in a related
// table its own condition needs (e.g. T_DETAIL_CONTROLE for a matricule
// agent). Bricks on different BASE tables still can't be combined.
public class QueryBrickDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    // Matches a DataTypeDefinition.Id in the owning catalog's DataTypes list.
    [JsonPropertyName("dataType")]
    public string DataType { get; set; } = "";

    [JsonPropertyName("table")]
    public string Table { get; set; } = "";

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "";

    // Optional: a related table this brick's own Condition needs (e.g. an
    // agent's matricule that lives on a detail/related table, not the base
    // table). Null when the condition only touches the base table.
    [JsonPropertyName("join")]
    public QueryBrickJoin? Join { get; set; }

    // A WHERE condition fragment, e.g. "c.DATE_CTL >= DATE '{{date}}' AND
    // c.DATE_CTL < DATE '{{date}}' + 1" -- {{name}} tokens are replaced with
    // the matching Parameters entry's value at compose time. Ignored when
    // Options is set (see below) -- a brick is either a fixed/parametrized
    // condition, or a named choice between a few fixed conditions, not both.
    [JsonPropertyName("condition")]
    public string Condition { get; set; } = "";

    [JsonPropertyName("parameters")]
    public List<BrickParameterDefinition> Parameters { get; set; } = new();

    // When set, this brick is a mutually-exclusive choice between a few
    // named, fully-fixed conditions -- e.g. "Résultat : OK / KO" for a coded
    // flag column, rather than one free-text {{token}}. Picking OK and KO as
    // two separate always-on bricks would otherwise AND them together into
    // an impossible, always-empty condition.
    [JsonPropertyName("options")]
    public List<BrickOptionDefinition>? Options { get; set; }

    // True for a brick QueryBrickCatalogService.BuildColumnBricks generated
    // from "columns" rather than read from the file's own "bricks" array --
    // never deserialized, so a hand-curated brick is always false. Lets the
    // view put curated and generated bricks under separate headers without
    // relying on each one's Id happening to start with "col_".
    public bool IsGenerated { get; set; }
}

public class QueryBrickJoin
{
    [JsonPropertyName("table")]
    public string Table { get; set; } = "";

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "";

    // A full join predicate, e.g. "d.CODE_CONTROLE = c.CODE_CONTROLE".
    [JsonPropertyName("on")]
    public string On { get; set; } = "";
}

public class BrickOptionDefinition
{
    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    // A full WHERE condition fragment, same shape as QueryBrickDefinition's
    // own Condition but with no {{token}}s -- each option is a complete,
    // fixed alternative, not a value plugged into a shared template.
    [JsonPropertyName("condition")]
    public string Condition { get; set; } = "";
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
