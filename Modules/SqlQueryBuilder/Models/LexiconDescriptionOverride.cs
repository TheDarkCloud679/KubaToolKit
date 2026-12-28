using System.Text.Json.Serialization;

namespace KubaToolKit.Modules.SqlQueryBuilder.Models;

// One table's editable title/description override, as read from (and
// written to) Config/sql-lexicon-descriptions.json by
// LexiconDescriptionsService -- kept separate from LexiconTableEntry so the
// lexicon's structure (Config/sql-lexicon.json: table/alias/columns/links,
// confirmed against the real schema) and its wording (freely editable,
// including by a colleague's import) never fight over the same file.
public class LexiconTableDescriptionOverride
{
    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("columns")]
    public Dictionary<string, string> Columns { get; set; } = new();
}
