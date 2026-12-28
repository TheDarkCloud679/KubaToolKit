using KubaToolKit.Modules.SqlQueryBuilder.Models;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Combines one or more selected bricks -- all on the same table -- into a
// single SELECT, substituting each brick's own parameter values into its
// {{token}}s before joining every brick's condition with AND. Bricks on
// different tables are refused rather than guessed into a join, since there
// isn't yet a confirmed relationship to build one from.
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

                condition = condition.Replace("{{" + parameter.Name + "}}", value);
            }

            conditions.Add(condition);
        }

        var sql =
            $"SELECT *\nFROM   {table} {alias}\nWHERE  {string.Join("\nAND    ", conditions)};";

        return new ComposeResult { Sql = sql };
    }
}
