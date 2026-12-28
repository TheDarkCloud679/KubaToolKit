using KubaToolKit.Modules.SqlQueryBuilder.Models;
using System.Text;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Combines one or more selected bricks -- all on the same BASE table -- into
// a single SELECT, substituting each brick's own parameter values into its
// {{token}}s before joining every brick's condition with AND. A brick may
// also declare one Join to a related table its own condition needs; distinct
// joins from several selected bricks are all added (deduplicated by alias).
// Bricks on different BASE tables are still refused rather than guessed into
// a join, since there isn't a confirmed relationship to build one from.
public static class SqlQueryComposer
{
    public sealed class ComposeResult
    {
        public string? Sql { get; init; }
        public string? Error { get; init; }
    }

    public static ComposeResult
    Compose(
        IReadOnlyList<QueryBrickDefinition> selectedBricks,
        IReadOnlyDictionary<string, string> parameterValues)
    {
        if (selectedBricks.Count == 0)
        {
            return new ComposeResult { Error = "Sélectionnez au moins une brique." };
        }

        var tables =
            selectedBricks
                .Select(b => b.Table)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        if (tables.Count > 1)
        {
            return new ComposeResult
            {
                Error =
                    $"Ces briques portent sur des tables différentes ({string.Join(", ", tables)}) -- "
                    + "combiner des briques de tables différentes (avec jointure) n'est pas encore pris en charge."
            };
        }

        var table = selectedBricks[0].Table;
        var alias = selectedBricks[0].Alias;

        var joins = new List<QueryBrickJoin>();

        foreach (var brick in selectedBricks)
        {
            if (brick.Join == null)
            {
                continue;
            }

            var existing =
                joins.FirstOrDefault(
                    j => string.Equals(j.Alias, brick.Join.Alias, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                joins.Add(brick.Join);
            }
            else if (!string.Equals(existing.Table, brick.Join.Table, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(existing.On, brick.Join.On, StringComparison.OrdinalIgnoreCase))
            {
                return new ComposeResult
                {
                    Error = $"Conflit de jointure sur l'alias \u00ab {brick.Join.Alias} \u00bb entre plusieurs briques sélectionnées."
                };
            }
        }

        var conditions = new List<string>();

        foreach (var brick in selectedBricks)
        {
            var condition = brick.Condition;

            foreach (var parameter in brick.Parameters)
            {
                if (!parameterValues.TryGetValue(parameter.Name, out var value)
                    || string.IsNullOrWhiteSpace(value))
                {
                    return new ComposeResult
                    {
                        Error = $"La brique \u00ab {brick.Name} \u00bb a besoin d'une valeur pour \u00ab {parameter.Label} \u00bb."
                    };
                }

                // Doubling any embedded single quote keeps a value like
                // O'Brien from breaking a condition that wraps the token in
                // SQL string literal quotes; harmless for a plain numeric or
                // date value, which never contains one.
                condition = condition.Replace("{{" + parameter.Name + "}}", value.Replace("'", "''"));
            }

            conditions.Add(condition);
        }

        var sqlBuilder = new StringBuilder();

        sqlBuilder.Append($"SELECT *\nFROM   {table} {alias}");

        foreach (var join in joins)
        {
            sqlBuilder.Append($"\nJOIN   {join.Table} {join.Alias} ON {join.On}");
        }

        sqlBuilder.Append($"\nWHERE  {string.Join("\nAND    ", conditions)};");

        return new ComposeResult { Sql = sqlBuilder.ToString() };
    }

    // The "Toute la table" bypass -- no bricks involved, so no WHERE at all.
    public static string
    ComposeSelectAll(
        string table,
        string alias) =>
        $"SELECT *\nFROM   {table} {alias};";
}
