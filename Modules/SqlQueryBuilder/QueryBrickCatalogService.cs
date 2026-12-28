using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Text.Json;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Same auto-create + hand-editable pattern as the app's other Config/*.json
// files (ArchitectureCardLabelsService, TableValueLabelsService...): seeded
// with the first confirmed bricks, then meant to be extended by hand (or by
// future "add a brick" tooling) as more business needs are identified and
// confirmed against the real schema -- never guessed.
public class QueryBrickCatalogService
{
    public static string CatalogFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "sql-query-bricks.json");

    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    private static readonly JsonDocumentOptions DocumentOptions =
        new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public string? LastError { get; private set; }

    public List<QueryBrickDefinition>
    Load()
    {
        LastError = null;

        var filePath = CatalogFile;
        var directory = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(filePath))
        {
            try
            {
                File.WriteAllText(filePath, SeedContent);
            }
            catch
            {
            }
        }

        try
        {
            var json = File.ReadAllText(filePath);

            using var document = JsonDocument.Parse(json, DocumentOptions);

            if (!document.RootElement.TryGetProperty("bricks", out var bricksElement))
            {
                LastError = "The file does not contain a \"bricks\" array.";

                return new List<QueryBrickDefinition>();
            }

            var bricks =
                JsonSerializer.Deserialize<List<QueryBrickDefinition>>(
                    bricksElement.GetRawText());

            return bricks ?? new List<QueryBrickDefinition>();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("QueryBrickCatalogService: failed to load sql-query-bricks.json.", ex);

            return new List<QueryBrickDefinition>();
        }
    }

    // The two bricks confirmed against the real schema and real data this
    // session: T_CONTROLE.INFRACTION is NULL or 0 for ~98% of controls
    // (confirmed by a GROUP BY on real data), with the remaining values
    // matching T_INFRACTION.CODE_INFRACTION for an actual infraction.
    private const string SeedContent =
        """
        {
          "_comment": "Une brique = une condition nommée et réutilisable sur UNE table. Plusieurs briques sur la même table se combinent en ET (voir SqlQueryComposer). {{nom}} dans condition est remplacé par la valeur du paramètre du même nom. Ajoutez vos propres briques ici une fois confirmées contre le vrai schéma -- ne jamais deviner une colonne ou un code. Cette clé _comment est ignorée.",
          "bricks": [
            {
              "id": "controle_sans_infraction",
              "name": "Contrôle sans infraction",
              "table": "T_CONTROLE",
              "alias": "c",
              "condition": "(c.INFRACTION IS NULL OR c.INFRACTION = 0)",
              "parameters": []
            },
            {
              "id": "controle_date",
              "name": "Contrôle à une date donnée",
              "table": "T_CONTROLE",
              "alias": "c",
              "condition": "c.DATE_CTL >= DATE '{{date}}' AND c.DATE_CTL < DATE '{{date}}' + 1",
              "parameters": [
                { "name": "date", "label": "Date du contrôle (AAAA-MM-JJ)", "example": "2026-10-16" }
              ]
            }
          ]
        }
        """;
}
