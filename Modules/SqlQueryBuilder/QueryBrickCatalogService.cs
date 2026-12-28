using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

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

    // The dataTypes/per-brick dataType fields were added after the module's
    // first release -- an already-existing catalog file on a machine that
    // tried v4.4.0 has neither, which left the new "type de données" combo
    // (and the whole filter list under it) empty. DataType is backfilled
    // from each brick's own Table so an upgrade from that first release
    // keeps working without the user having to re-edit the file by hand.
    private static readonly Dictionary<string, string> TableToDataType =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["T_CONTROLE"] = "controle",
            ["T_SESSION"] = "session",
            ["T_VENTE"] = "vente",
            ["T_TRANSACTION_DELO"] = "validation",
            ["T_TRANSACTION"] = "validation",
        };

    private static readonly List<DataTypeDefinition> DefaultDataTypes =
        new()
        {
            new DataTypeDefinition { Id = "controle", Label = "Contrôle" },
            new DataTypeDefinition { Id = "session", Label = "Session" },
            new DataTypeDefinition { Id = "vente", Label = "Vente" },
            new DataTypeDefinition { Id = "validation", Label = "Validation (passage carte)" },
        };

    public string? LastError { get; private set; }

    // Set after a Load() that had to backfill one or more bricks' dataType
    // from a table this service doesn't recognize -- those bricks were kept
    // (nothing is deleted), but won't show up under any "type de données"
    // until a "dataType" is added for them by hand in the catalog file.
    public List<string> UnmappedBrickNames { get; private set; } = new();

    public QueryBrickCatalog
    Load()
    {
        LastError = null;
        UnmappedBrickNames = new List<string>();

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

                return new QueryBrickCatalog();
            }

            var bricks =
                JsonSerializer.Deserialize<List<QueryBrickDefinition>>(
                    bricksElement.GetRawText())
                ?? new List<QueryBrickDefinition>();

            var hasDataTypes = document.RootElement.TryGetProperty("dataTypes", out var dataTypesElement);

            var dataTypes =
                hasDataTypes
                    ? JsonSerializer.Deserialize<List<DataTypeDefinition>>(dataTypesElement.GetRawText())
                        ?? new List<DataTypeDefinition>()
                    : new List<DataTypeDefinition>(DefaultDataTypes);

            var needsRewrite = !hasDataTypes;

            foreach (var brick in bricks)
            {
                if (!string.IsNullOrWhiteSpace(brick.DataType))
                {
                    continue;
                }

                if (TableToDataType.TryGetValue(brick.Table, out var inferredDataType))
                {
                    brick.DataType = inferredDataType;
                    needsRewrite = true;
                }
                else
                {
                    UnmappedBrickNames.Add(brick.Name);
                }
            }

            if (needsRewrite)
            {
                TryWriteUpgradedFile(document, dataTypes, bricks);
            }

            return new QueryBrickCatalog
            {
                DataTypes = dataTypes,
                Bricks = bricks
            };
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("QueryBrickCatalogService: failed to load sql-query-bricks.json.", ex);

            return new QueryBrickCatalog();
        }
    }

    // Best effort -- if this fails, the in-memory catalog (already backfilled
    // above) is still usable for this run; the file just gets re-upgraded
    // again on the next Load().
    private void
    TryWriteUpgradedFile(
        JsonDocument original,
        List<DataTypeDefinition> dataTypes,
        List<QueryBrickDefinition> bricks)
    {
        try
        {
            var root = new JsonObject();

            if (original.RootElement.TryGetProperty("_comment", out var commentElement))
            {
                root["_comment"] = commentElement.GetString();
            }

            root["dataTypes"] = JsonSerializer.SerializeToNode(dataTypes, SerializerOptions);
            root["bricks"] = JsonSerializer.SerializeToNode(bricks, SerializerOptions);

            File.WriteAllText(CatalogFile, root.ToJsonString(SerializerOptions));
        }
        catch (Exception ex)
        {
            Logger.Error("QueryBrickCatalogService: failed to upgrade sql-query-bricks.json.", ex);
        }
    }

    // Bricks confirmed against the real schema (and, for controle_sans_infraction,
    // against real data this session: T_CONTROLE.INFRACTION is NULL or 0 for
    // ~98% of controls, the rest matching a real T_INFRACTION.CODE_INFRACTION).
    //
    // Two things worth flagging about the "join" bricks below, since none of
    // these relationships has a declared FK in Oracle -- they follow naming
    // convention only, same as controle_sans_infraction's own
    // CODERESULTAT/MOTIF/NUMINFRACTION columns:
    //   - session_matricule_agent assumes T_SESSION.ID_UTILISATEUR links to
    //     T_UTILISATEURS.ID_UTILISATEUR (very likely, but unconfirmed).
    //   - "validation" only covers T_TRANSACTION_DELO for now, not the plain
    //     T_TRANSACTION table -- T_TRANSACTION_DELO has a real declared FK to
    //     T_SESSION on CODE_SESSION, which is what validation_delo_date needs
    //     for its date filter; T_TRANSACTION has no such FK and no date
    //     column of its own, so a date filter for it isn't possible yet.
    private const string SeedContent =
        """
        {
          "_comment": "Une brique = une condition nommée et réutilisable sur UNE table de base, rangée sous un dataType (le premier niveau du sélecteur : Contrôle, Session...). Plusieurs briques du même dataType se combinent en ET (voir SqlQueryComposer). Une brique peut avoir un \"join\" vers une table liée dont sa condition a besoin (ex : T_DETAIL_CONTROLE pour un matricule agent) -- plusieurs briques sélectionnées ensemble doivent rester sur la MÊME table de base. {{nom}} dans condition est remplacé par la valeur du paramètre du même nom. Ajoutez vos propres briques/dataTypes ici une fois confirmés contre le vrai schéma -- ne jamais deviner une colonne ou un code. Cette clé _comment est ignorée.",
          "dataTypes": [
            { "id": "controle", "label": "Contrôle" },
            { "id": "session", "label": "Session" },
            { "id": "vente", "label": "Vente" },
            { "id": "validation", "label": "Validation (passage carte)" }
          ],
          "bricks": [
            {
              "id": "controle_sans_infraction",
              "name": "Contrôle sans infraction",
              "dataType": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "condition": "(c.INFRACTION IS NULL OR c.INFRACTION = 0)",
              "parameters": []
            },
            {
              "id": "controle_date",
              "name": "Contrôle à une date donnée",
              "dataType": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "condition": "c.DATE_CTL >= DATE '{{date}}' AND c.DATE_CTL < DATE '{{date}}' + 1",
              "parameters": [
                { "name": "date", "label": "Date du contrôle (AAAA-MM-JJ)", "example": "2026-10-16" }
              ]
            },
            {
              "id": "controle_matricule_agent",
              "name": "Contrôle par matricule agent",
              "dataType": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "join": { "table": "T_DETAIL_CONTROLE", "alias": "d", "on": "d.CODE_CONTROLE = c.CODE_CONTROLE" },
              "condition": "d.MATRICULE = {{matricule}}",
              "parameters": [
                { "name": "matricule", "label": "Matricule de l'agent", "example": "12345" }
              ]
            },
            {
              "id": "session_date",
              "name": "Session à une date donnée",
              "dataType": "session",
              "table": "T_SESSION",
              "alias": "s",
              "condition": "s.HEURE_DATE_OUV >= DATE '{{date}}' AND s.HEURE_DATE_OUV < DATE '{{date}}' + 1",
              "parameters": [
                { "name": "date", "label": "Date de la session (AAAA-MM-JJ)", "example": "2026-10-16" }
              ]
            },
            {
              "id": "session_matricule_agent",
              "name": "Session par matricule agent",
              "dataType": "session",
              "table": "T_SESSION",
              "alias": "s",
              "join": { "table": "T_UTILISATEURS", "alias": "u", "on": "u.ID_UTILISATEUR = s.ID_UTILISATEUR" },
              "condition": "u.MATRICULE = {{matricule}}",
              "parameters": [
                { "name": "matricule", "label": "Matricule de l'agent", "example": "12345" }
              ]
            },
            {
              "id": "vente_date",
              "name": "Vente à une date donnée",
              "dataType": "vente",
              "table": "T_VENTE",
              "alias": "v",
              "condition": "v.DATE_AFFECTATION >= DATE '{{date}}' AND v.DATE_AFFECTATION < DATE '{{date}}' + 1",
              "parameters": [
                { "name": "date", "label": "Date de la vente (AAAA-MM-JJ)", "example": "2026-10-16" }
              ]
            },
            {
              "id": "validation_delo_date",
              "name": "Transaction (délégué) à une date donnée",
              "dataType": "validation",
              "table": "T_TRANSACTION_DELO",
              "alias": "t",
              "join": { "table": "T_SESSION", "alias": "s", "on": "s.CODE_SESSION = t.CODE_SESSION" },
              "condition": "s.HEURE_DATE_OUV >= DATE '{{date}}' AND s.HEURE_DATE_OUV < DATE '{{date}}' + 1",
              "parameters": [
                { "name": "date", "label": "Date de la transaction (AAAA-MM-JJ)", "example": "2026-10-16" }
              ]
            },
            {
              "id": "validation_delo_agent_vente",
              "name": "Transaction (délégué) par agent de vente",
              "dataType": "validation",
              "table": "T_TRANSACTION_DELO",
              "alias": "t",
              "condition": "t.AGENT_VENTE = {{matricule}}",
              "parameters": [
                { "name": "matricule", "label": "Matricule de l'agent de vente", "example": "12345" }
              ]
            }
          ]
        }
        """;
}
