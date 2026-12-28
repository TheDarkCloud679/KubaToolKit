using KubaToolKit.Modules.SqlQueryBuilder.Models;
using System.Text;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Builds a SELECT across the tables the user checked, in the order they
// checked them -- the first is the base FROM table; each later one must
// have a known link (either direction) to a table already in the query, or
// composing fails rather than guessing a cross join.
public static class JoinComposer
{
    public enum JoinType
    {
        Inner,
        Left,
        Right,
        Full
    }

    public sealed class ComposeResult
    {
        public string? Sql { get; init; }
        public string? Error { get; init; }
    }

    public static ComposeResult
    Compose(
        IReadOnlyList<LexiconTableEntry> orderedSelectedTables,
        IReadOnlyDictionary<string, JoinType> joinTypeByTableId)
    {
        if (orderedSelectedTables.Count == 0)
        {
            return new ComposeResult { Error = "Sélectionnez au moins une table." };
        }

        var included = new List<LexiconTableEntry> { orderedSelectedTables[0] };

        var sql = new StringBuilder();

        sql.Append($"SELECT *\nFROM   {orderedSelectedTables[0].Table} {orderedSelectedTables[0].Alias}");

        for (var i = 1; i < orderedSelectedTables.Count; i++)
        {
            var next = orderedSelectedTables[i];

            LexiconLinkEntry? link = null;

            foreach (var candidate in included)
            {
                link = next.Links.FirstOrDefault(l => string.Equals(l.TargetId, candidate.Id, StringComparison.OrdinalIgnoreCase));

                if (link != null)
                {
                    break;
                }

                link = candidate.Links.FirstOrDefault(l => string.Equals(l.TargetId, next.Id, StringComparison.OrdinalIgnoreCase));

                if (link != null)
                {
                    break;
                }
            }

            if (link == null)
            {
                return new ComposeResult
                {
                    Error =
                        $"Aucun lien connu entre \u00ab {next.Description} \u00bb et les tables d\u00e9j\u00e0 s\u00e9lectionn\u00e9es -- "
                        + "combiner des tables sans lien confirm\u00e9 (avec une jointure devin\u00e9e) n'est pas pris en charge."
                };
            }

            var joinType = joinTypeByTableId.TryGetValue(next.Id, out var type) ? type : JoinType.Inner;

            var keyword =
                joinType switch
                {
                    JoinType.Left => "LEFT JOIN",
                    JoinType.Right => "RIGHT JOIN",
                    JoinType.Full => "FULL JOIN",
                    _ => "JOIN"
                };

            sql.Append($"\n{keyword,-10}{next.Table} {next.Alias} ON {link.On}");

            included.Add(next);
        }

        sql.Append(';');

        return new ComposeResult { Sql = sql.ToString() };
    }
}
