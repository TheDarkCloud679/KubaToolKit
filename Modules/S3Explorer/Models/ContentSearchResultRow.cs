namespace KubaToolKit.Modules.S3Explorer.Models;

// One row of S3ContentSearchWindow's live results list -- recomputed from
// the in-memory loaded files on every keystroke, not persisted anywhere.
public class ContentSearchResultRow
{
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public int MatchCount { get; set; }
    public string Snippet { get; set; } = "";

    public string MatchCountDisplay =>
        MatchCount == 1 ? "1 match" : $"{MatchCount} matches";
}
