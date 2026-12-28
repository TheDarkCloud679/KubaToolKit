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
            new DataTypeDefinition { Id = "controle", Label = "Contrôle", Table = "T_CONTROLE", Alias = "c" },
            new DataTypeDefinition { Id = "session", Label = "Session", Table = "T_SESSION", Alias = "s" },
            new DataTypeDefinition { Id = "vente", Label = "Vente", Table = "T_VENTE", Alias = "v" },
            new DataTypeDefinition { Id = "validation", Label = "Validation", Table = "T_TRANSACTION_DELO", Alias = "t" },
        };

    // An already-migrated file (v4.5.1+) has this exact label baked in --
    // rename it in place on the next Load() rather than leaving it stuck,
    // since labels aren't something a user would hand-customize to match.
    private const string OldValidationLabel = "Validation (passage carte)";

    // Replaces the old "controle_sans_infraction" brick on an already
    // migrated file -- see the Load() migration step below.
    private static readonly QueryBrickDefinition ControleResultatBrick =
        new()
        {
            Id = "controle_resultat",
            Name = "Résultat",
            DataType = "controle",
            Table = "T_CONTROLE",
            Alias = "c",
            Options = new List<BrickOptionDefinition>
            {
                new() { Label = "OK (sans infraction)", Condition = "(c.INFRACTION IS NULL OR c.INFRACTION = 0)" },
                new() { Label = "KO (avec infraction)", Condition = "(c.INFRACTION IS NOT NULL AND c.INFRACTION <> 0)" },
            }
        };

    // Added on an already migrated file by the Load() migration step below
    // -- PAYE is NOT NULL, confirmed by the user: 0 = payé, 1 = non payé.
    private static readonly QueryBrickDefinition ControlePaiementBrick =
        new()
        {
            Id = "controle_paiement",
            Name = "Paiement",
            DataType = "controle",
            Table = "T_CONTROLE",
            Alias = "c",
            Options = new List<BrickOptionDefinition>
            {
                new() { Label = "Payé (OK)", Condition = "c.PAYE = 0" },
                new() { Label = "Non payé (KO)", Condition = "c.PAYE = 1" },
            }
        };

    // Oracle DATA_TYPE per column, confirmed against ALL_TAB_COLUMNS, for
    // every column of each DataType's base table. Drives the one generic
    // "Colonne : X" filter brick per column that Load() adds alongside the
    // hand-curated ones (see BuildColumnBricks) -- BLOB/unsupported columns
    // (none in these four tables today) are left out rather than guessed
    // into a broken equality filter.
    private static readonly Dictionary<string, List<TableColumnDefinition>> DefaultColumnsByDataType =
        new()
        {
            ["controle"] = Columns(
                ("CODE_CONTROLE", "NUMBER"), ("CODE_LOCALISATION", "NUMBER"), ("CODERESULTAT", "NUMBER"),
                ("NUMEROCARTE", "NUMBER"), ("TYPECONTROL", "NUMBER"), ("INFRACTION", "NUMBER"),
                ("MOTIF", "NUMBER"), ("NUMINFRACTION", "NUMBER"), ("CODE_TITRE", "NUMBER"),
                ("ID_TYPE_CARTE", "NUMBER"), ("ID_SOCIETE", "NUMBER"), ("SERIALPRDT", "NUMBER"),
                ("NBPASS", "NUMBER"), ("DATE_CTL", "DATE"), ("ID_SOCIETE_SESSION", "NUMBER"),
                ("ID_SOCIETE_LIGNE", "NUMBER"), ("COMPTEUR_TRANSACTION", "NUMBER"), ("NUM_EQUIPEMENT", "NUMBER"),
                ("SYSTEMCODE", "NUMBER"), ("CODE_RESEAU", "NUMBER"), ("PAYE", "NUMBER"),
                ("MODE_REGLEMENT", "NUMBER"), ("MONTANT_PV", "NUMBER"), ("MODIFIE", "NUMBER"),
                ("FG_EXPORT", "NUMBER"), ("DT_AUTOLASTCHANGE", "DATE")),

            ["session"] = Columns(
                ("CODE_SESSION", "NUMBER"), ("HEURE_DATE_OUV", "DATE"), ("HEURE_DATE_FER", "DATE"),
                ("ID_UTILISATEUR", "NUMBER"), ("CODE_EQUIPEMENT", "NUMBER"), ("CAISSE", "NUMBER"),
                ("ANNULE", "NUMBER"), ("CLEDEVISE", "NUMBER"), ("MODIFIE", "NUMBER"),
                ("TYPESESSION", "NUMBER"), ("ID_SOCIETE", "NUMBER"), ("NUM_SERV", "NUMBER"),
                ("NUM_SESS", "NUMBER"), ("ID_DOMAINE", "NUMBER"), ("ID_VERSION_GT", "NUMBER"),
                ("FILE_NAME", "NVARCHAR2"), ("ID_VERSION_CRD", "NUMBER"), ("MODE_SESS_OPEN", "NUMBER"),
                ("MODE_SESS_CLOSE", "NUMBER"), ("DATA_IMPORTE", "NUMBER"), ("MODE_TRANSPORT", "NUMBER"),
                ("NIVEAU_POLLUTION", "NUMBER"), ("CODE_EQUIPE", "NUMBER"), ("DATE_INTEGRATION", "DATE"),
                ("P_WEEK_53", "NUMBER"), ("P_WEEK_106", "NUMBER"), ("BLOCK_ID", "NUMBER"),
                ("ID_UTILISATEUR2", "NUMBER"), ("ID_SOCIETE2", "NUMBER"), ("LOCALISATION", "NUMBER"),
                ("CO_EQUIPEMENT", "NUMBER"), ("CO_LOCALISATION", "NUMBER"), ("ID_SYSTEM_CODE", "NUMBER"),
                ("CO_SERVICE_EXTERNAL_NAME", "NVARCHAR2"), ("NU_TURNOVER", "NUMBER"), ("DT_AUTOLASTCHANGE", "DATE")),

            ["vente"] = Columns(
                ("ID_VENTE", "NUMBER"), ("ID_LOCALISATION_TRF", "NUMBER"), ("ID_CLASSE_LOCALISATION", "NUMBER"),
                ("ID_CLASSE_PRODUIT", "NUMBER"), ("ID_PRODUIT", "NUMBER"), ("DATE_AFFECTATION", "DATE"),
                ("SIGNATURE", "NUMBER")),

            ["validation"] = Columns(
                ("CODE_TRANSACTION_DELO", "NUMBER"), ("CODE_SESSION", "NUMBER"), ("CODE_PRODUIT", "NUMBER"),
                ("CODE_TYPE_TRANSACTION", "NUMBER"), ("NBRE_PASS", "NUMBER"), ("CLEDEVISE", "NUMBER"),
                ("DEST", "NUMBER"), ("NUM_SERIE", "NUMBER"), ("MODIFIE", "NUMBER"),
                ("CHRONOLOGIE", "NUMBER"), ("ID_TYPE_CARTE", "NUMBER"), ("ID_SOCIETE", "NUMBER"),
                ("SERIALPRDT", "NUMBER"), ("DEBIT_PMT", "NUMBER"), ("DEBIT_UNITE", "NUMBER"),
                ("DEBIT_SECTION", "NUMBER"), ("ID_SOCIETE_AT", "NUMBER"), ("ID_SOCIETE_SESSION", "NUMBER"),
                ("ID_SOCIETE_MISSION", "NUMBER"), ("DFV_PRODUIT", "NUMBER"), ("SOLDE_RESTANT", "NUMBER"),
                ("STATUS_CARTE", "NUMBER"), ("ID_COMMERCIAL", "NUMBER"), ("COMPTEUR_TRANSACTION", "NUMBER"),
                ("CODE_RESEAU", "NUMBER"), ("NUM_POOLING", "NUMBER"), ("AGENT_VENTE", "NUMBER"),
                ("NUM_EQUIPEMENT", "NUMBER"), ("SYSTEMCODE", "NUMBER"), ("NIVEAU_CORRESPONDANCE", "NUMBER"),
                ("DT_AUTOLASTCHANGE", "DATE"), ("LB_PRODUCT_LABEL", "NVARCHAR2")),
        };

    // Oracle types this service knows how to turn into a safe, correctly
    // quoted equality (or day-range, for dates) filter. Anything else --
    // BLOB in particular -- is left out of the generated columns rather than
    // guessed into a broken filter.
    private static readonly HashSet<string> UnsupportedColumnTypes =
        new(StringComparer.OrdinalIgnoreCase) { "BLOB", "CLOB", "RAW", "LONG RAW" };

    // Columns a hand-curated brick already covers with a clearer, named
    // choice (e.g. INFRACTION -> the "Résultat" OK/KO brick below) -- left
    // out of the generic per-column list so there's exactly one obvious way
    // to filter on them, not a redundant raw-code one sitting next to it.
    private static readonly Dictionary<string, HashSet<string>> ColumnsCoveredByCuratedBricks =
        new()
        {
            ["controle"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "INFRACTION", "PAYE" },
        };

    private static List<TableColumnDefinition>
    Columns(
        params (string Name, string Type)[] columns) =>
        columns
            .Select(c => new TableColumnDefinition { Name = c.Name, Type = c.Type })
            .ToList();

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

            // A file upgraded by the previous release (v4.5.1) already has
            // "dataTypes", but without Table/Alias (added since) -- backfill
            // those too, from the well-known defaults, matched by Id.
            foreach (var dataType in dataTypes)
            {
                if (!string.IsNullOrWhiteSpace(dataType.Table))
                {
                    continue;
                }

                var defaultDataType =
                    DefaultDataTypes.FirstOrDefault(
                        d => string.Equals(d.Id, dataType.Id, StringComparison.OrdinalIgnoreCase));

                if (defaultDataType != null)
                {
                    dataType.Table = defaultDataType.Table;
                    dataType.Alias = defaultDataType.Alias;
                    needsRewrite = true;
                }
            }

            foreach (var dataType in dataTypes)
            {
                if (string.Equals(dataType.Label, OldValidationLabel, StringComparison.Ordinal))
                {
                    dataType.Label = "Validation";
                    needsRewrite = true;
                }
            }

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

            // Replaces the old single-condition "Contrôle sans infraction"
            // checkbox (already persisted on a machine that ran an earlier
            // release) with the OK/KO options brick below -- checking both
            // the old brick's negation separately wasn't possible, and this
            // is strictly more capable, so it's a straight swap rather than
            // something left for the user to redo by hand.
            var oldInfractionBrickIndex =
                bricks.FindIndex(
                    b => string.Equals(b.Id, "controle_sans_infraction", StringComparison.OrdinalIgnoreCase));

            if (oldInfractionBrickIndex >= 0)
            {
                bricks[oldInfractionBrickIndex] = ControleResultatBrick;
                needsRewrite = true;
            }

            // New brick added after the first options-based release -- an
            // already migrated file doesn't have it yet.
            if (!bricks.Any(b => string.Equals(b.Id, "controle_paiement", StringComparison.OrdinalIgnoreCase)))
            {
                bricks.Add(ControlePaiementBrick);
                needsRewrite = true;
            }

            var hasColumns = document.RootElement.TryGetProperty("columns", out var columnsElement);

            var columnsByDataType =
                hasColumns
                    ? JsonSerializer.Deserialize<Dictionary<string, List<TableColumnDefinition>>>(columnsElement.GetRawText())
                        ?? new Dictionary<string, List<TableColumnDefinition>>()
                    : new Dictionary<string, List<TableColumnDefinition>>();

            foreach (var dataType in dataTypes)
            {
                if (columnsByDataType.ContainsKey(dataType.Id))
                {
                    continue;
                }

                if (DefaultColumnsByDataType.TryGetValue(dataType.Id, out var defaultColumns))
                {
                    columnsByDataType[dataType.Id] = defaultColumns;
                    needsRewrite = true;
                }
            }

            if (needsRewrite)
            {
                TryWriteUpgradedFile(document, dataTypes, bricks, columnsByDataType);
            }

            foreach (var dataType in dataTypes)
            {
                if (!columnsByDataType.TryGetValue(dataType.Id, out var columns))
                {
                    continue;
                }

                bricks.AddRange(BuildColumnBricks(dataType, columns));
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

    // One generic brick per column of a DataType's base table -- these are
    // generated fresh on every Load() from "columns" rather than stored in
    // the file's own "bricks" array, so that array stays focused on
    // hand-curated, named business rules. IsGenerated lets the view show
    // them under their own "Colonnes" group instead of repeating that word
    // in every single row's own name.
    private static List<QueryBrickDefinition>
    BuildColumnBricks(
        DataTypeDefinition dataType,
        List<TableColumnDefinition> columns)
    {
        var result = new List<QueryBrickDefinition>();

        ColumnsCoveredByCuratedBricks.TryGetValue(dataType.Id, out var coveredColumns);

        foreach (var column in columns)
        {
            if (UnsupportedColumnTypes.Contains(column.Type))
            {
                continue;
            }

            if (coveredColumns != null && coveredColumns.Contains(column.Name))
            {
                continue;
            }

            var parameterName = $"col_{column.Name}";
            var qualifiedColumn = $"{dataType.Alias}.{column.Name}";

            string condition;
            string label;
            string example;

            if (string.Equals(column.Type, "DATE", StringComparison.OrdinalIgnoreCase))
            {
                condition =
                    $"{qualifiedColumn} >= DATE '{{{{{parameterName}}}}}' AND {qualifiedColumn} < DATE '{{{{{parameterName}}}}}' + 1";
                label = $"{column.Name} -- jour (AAAA-MM-JJ)";
                example = "2026-10-16";
            }
            else if (string.Equals(column.Type, "NUMBER", StringComparison.OrdinalIgnoreCase))
            {
                condition = $"{qualifiedColumn} = {{{{{parameterName}}}}}";
                label = column.Name;
                example = "123";
            }
            else
            {
                condition = $"{qualifiedColumn} = '{{{{{parameterName}}}}}'";
                label = column.Name;
                example = "texte";
            }

            result.Add(
                new QueryBrickDefinition
                {
                    Id = $"col_{dataType.Table}_{column.Name}",
                    Name = column.Name,
                    DataType = dataType.Id,
                    Table = dataType.Table,
                    Alias = dataType.Alias,
                    IsGenerated = true,
                    Condition = condition,
                    Parameters = new List<BrickParameterDefinition>
                    {
                        new BrickParameterDefinition
                        {
                            Name = parameterName,
                            Label = label,
                            Example = example
                        }
                    }
                });
        }

        return result;
    }

    // Best effort -- if this fails, the in-memory catalog (already backfilled
    // above) is still usable for this run; the file just gets re-upgraded
    // again on the next Load().
    private void
    TryWriteUpgradedFile(
        JsonDocument original,
        List<DataTypeDefinition> dataTypes,
        List<QueryBrickDefinition> bricks,
        Dictionary<string, List<TableColumnDefinition>> columnsByDataType)
    {
        try
        {
            var root = new JsonObject();

            if (original.RootElement.TryGetProperty("_comment", out var commentElement))
            {
                root["_comment"] = commentElement.GetString();
            }

            root["dataTypes"] = JsonSerializer.SerializeToNode(dataTypes, SerializerOptions);
            root["columns"] = JsonSerializer.SerializeToNode(columnsByDataType, SerializerOptions);
            root["bricks"] = JsonSerializer.SerializeToNode(bricks, SerializerOptions);

            File.WriteAllText(CatalogFile, root.ToJsonString(SerializerOptions));
        }
        catch (Exception ex)
        {
            Logger.Error("QueryBrickCatalogService: failed to upgrade sql-query-bricks.json.", ex);
        }
    }

    // Bricks confirmed against the real schema (and, for controle_resultat,
    // against real data this session: T_CONTROLE.INFRACTION is NULL or 0 for
    // ~98% of controls, the rest matching a real T_INFRACTION.CODE_INFRACTION).
    //
    // Two things worth flagging about the "join" bricks below, since none of
    // these relationships has a declared FK in Oracle -- they follow naming
    // convention only, same as controle_resultat's own
    // CODERESULTAT/MOTIF/NUMINFRACTION columns:
    //   - session_matricule_agent assumes T_SESSION.ID_UTILISATEUR links to
    //     T_UTILISATEURS.ID_UTILISATEUR (very likely, but unconfirmed).
    //   - "validation" only covers T_TRANSACTION_DELO for now, not the plain
    //     T_TRANSACTION table -- T_TRANSACTION_DELO has a real declared FK to
    //     T_SESSION on CODE_SESSION, which is what validation_delo_date needs
    //     for its date filter; T_TRANSACTION has no such FK and no date
    //     column of its own, so a date filter for it isn't possible yet.
    //
    // "columns" below (one entry per DataType) is what Load() turns into a
    // generic "Colonne : X" filter per column (see BuildColumnBricks) -- it's
    // confirmed against ALL_TAB_COLUMNS, same as everything else here.
    private const string SeedContent =
        """
        {
          "_comment": "Une brique = une condition nommée et réutilisable sur UNE table de base, rangée sous un dataType (le premier niveau du sélecteur : Contrôle, Session...). Plusieurs briques du même dataType se combinent en ET (voir SqlQueryComposer). Une brique peut avoir un \"join\" vers une table liée dont sa condition a besoin (ex : T_DETAIL_CONTROLE pour un matricule agent) -- plusieurs briques sélectionnées ensemble doivent rester sur la MÊME table de base. {{nom}} dans condition est remplacé par la valeur du paramètre du même nom. \"columns\" liste, pour chaque dataType, les colonnes de sa table -- un filtre générique \"Colonne : X\" est généré automatiquement pour chacune (voir QueryBrickCatalogService.BuildColumnBricks), inutile de les dupliquer dans \"bricks\". Ajoutez vos propres briques/dataTypes/columns ici une fois confirmés contre le vrai schéma -- ne jamais deviner une colonne ou un code. Cette clé _comment est ignorée.",
          "dataTypes": [
            { "id": "controle", "label": "Contrôle", "table": "T_CONTROLE", "alias": "c" },
            { "id": "session", "label": "Session", "table": "T_SESSION", "alias": "s" },
            { "id": "vente", "label": "Vente", "table": "T_VENTE", "alias": "v" },
            { "id": "validation", "label": "Validation", "table": "T_TRANSACTION_DELO", "alias": "t" }
          ],
          "columns": {
            "controle": [
              { "name": "CODE_CONTROLE", "type": "NUMBER" }, { "name": "CODE_LOCALISATION", "type": "NUMBER" },
              { "name": "CODERESULTAT", "type": "NUMBER" }, { "name": "NUMEROCARTE", "type": "NUMBER" },
              { "name": "TYPECONTROL", "type": "NUMBER" }, { "name": "INFRACTION", "type": "NUMBER" },
              { "name": "MOTIF", "type": "NUMBER" }, { "name": "NUMINFRACTION", "type": "NUMBER" },
              { "name": "CODE_TITRE", "type": "NUMBER" }, { "name": "ID_TYPE_CARTE", "type": "NUMBER" },
              { "name": "ID_SOCIETE", "type": "NUMBER" }, { "name": "SERIALPRDT", "type": "NUMBER" },
              { "name": "NBPASS", "type": "NUMBER" }, { "name": "DATE_CTL", "type": "DATE" },
              { "name": "ID_SOCIETE_SESSION", "type": "NUMBER" }, { "name": "ID_SOCIETE_LIGNE", "type": "NUMBER" },
              { "name": "COMPTEUR_TRANSACTION", "type": "NUMBER" }, { "name": "NUM_EQUIPEMENT", "type": "NUMBER" },
              { "name": "SYSTEMCODE", "type": "NUMBER" }, { "name": "CODE_RESEAU", "type": "NUMBER" },
              { "name": "PAYE", "type": "NUMBER" }, { "name": "MODE_REGLEMENT", "type": "NUMBER" },
              { "name": "MONTANT_PV", "type": "NUMBER" }, { "name": "MODIFIE", "type": "NUMBER" },
              { "name": "FG_EXPORT", "type": "NUMBER" }, { "name": "DT_AUTOLASTCHANGE", "type": "DATE" }
            ],
            "session": [
              { "name": "CODE_SESSION", "type": "NUMBER" }, { "name": "HEURE_DATE_OUV", "type": "DATE" },
              { "name": "HEURE_DATE_FER", "type": "DATE" }, { "name": "ID_UTILISATEUR", "type": "NUMBER" },
              { "name": "CODE_EQUIPEMENT", "type": "NUMBER" }, { "name": "CAISSE", "type": "NUMBER" },
              { "name": "ANNULE", "type": "NUMBER" }, { "name": "CLEDEVISE", "type": "NUMBER" },
              { "name": "MODIFIE", "type": "NUMBER" }, { "name": "TYPESESSION", "type": "NUMBER" },
              { "name": "ID_SOCIETE", "type": "NUMBER" }, { "name": "NUM_SERV", "type": "NUMBER" },
              { "name": "NUM_SESS", "type": "NUMBER" }, { "name": "ID_DOMAINE", "type": "NUMBER" },
              { "name": "ID_VERSION_GT", "type": "NUMBER" }, { "name": "FILE_NAME", "type": "NVARCHAR2" },
              { "name": "ID_VERSION_CRD", "type": "NUMBER" }, { "name": "MODE_SESS_OPEN", "type": "NUMBER" },
              { "name": "MODE_SESS_CLOSE", "type": "NUMBER" }, { "name": "DATA_IMPORTE", "type": "NUMBER" },
              { "name": "MODE_TRANSPORT", "type": "NUMBER" }, { "name": "NIVEAU_POLLUTION", "type": "NUMBER" },
              { "name": "CODE_EQUIPE", "type": "NUMBER" }, { "name": "DATE_INTEGRATION", "type": "DATE" },
              { "name": "P_WEEK_53", "type": "NUMBER" }, { "name": "P_WEEK_106", "type": "NUMBER" },
              { "name": "BLOCK_ID", "type": "NUMBER" }, { "name": "ID_UTILISATEUR2", "type": "NUMBER" },
              { "name": "ID_SOCIETE2", "type": "NUMBER" }, { "name": "LOCALISATION", "type": "NUMBER" },
              { "name": "CO_EQUIPEMENT", "type": "NUMBER" }, { "name": "CO_LOCALISATION", "type": "NUMBER" },
              { "name": "ID_SYSTEM_CODE", "type": "NUMBER" }, { "name": "CO_SERVICE_EXTERNAL_NAME", "type": "NVARCHAR2" },
              { "name": "NU_TURNOVER", "type": "NUMBER" }, { "name": "DT_AUTOLASTCHANGE", "type": "DATE" }
            ],
            "vente": [
              { "name": "ID_VENTE", "type": "NUMBER" }, { "name": "ID_LOCALISATION_TRF", "type": "NUMBER" },
              { "name": "ID_CLASSE_LOCALISATION", "type": "NUMBER" }, { "name": "ID_CLASSE_PRODUIT", "type": "NUMBER" },
              { "name": "ID_PRODUIT", "type": "NUMBER" }, { "name": "DATE_AFFECTATION", "type": "DATE" },
              { "name": "SIGNATURE", "type": "NUMBER" }
            ],
            "validation": [
              { "name": "CODE_TRANSACTION_DELO", "type": "NUMBER" }, { "name": "CODE_SESSION", "type": "NUMBER" },
              { "name": "CODE_PRODUIT", "type": "NUMBER" }, { "name": "CODE_TYPE_TRANSACTION", "type": "NUMBER" },
              { "name": "NBRE_PASS", "type": "NUMBER" }, { "name": "CLEDEVISE", "type": "NUMBER" },
              { "name": "DEST", "type": "NUMBER" }, { "name": "NUM_SERIE", "type": "NUMBER" },
              { "name": "MODIFIE", "type": "NUMBER" }, { "name": "CHRONOLOGIE", "type": "NUMBER" },
              { "name": "ID_TYPE_CARTE", "type": "NUMBER" }, { "name": "ID_SOCIETE", "type": "NUMBER" },
              { "name": "SERIALPRDT", "type": "NUMBER" }, { "name": "DEBIT_PMT", "type": "NUMBER" },
              { "name": "DEBIT_UNITE", "type": "NUMBER" }, { "name": "DEBIT_SECTION", "type": "NUMBER" },
              { "name": "ID_SOCIETE_AT", "type": "NUMBER" }, { "name": "ID_SOCIETE_SESSION", "type": "NUMBER" },
              { "name": "ID_SOCIETE_MISSION", "type": "NUMBER" }, { "name": "DFV_PRODUIT", "type": "NUMBER" },
              { "name": "SOLDE_RESTANT", "type": "NUMBER" }, { "name": "STATUS_CARTE", "type": "NUMBER" },
              { "name": "ID_COMMERCIAL", "type": "NUMBER" }, { "name": "COMPTEUR_TRANSACTION", "type": "NUMBER" },
              { "name": "CODE_RESEAU", "type": "NUMBER" }, { "name": "NUM_POOLING", "type": "NUMBER" },
              { "name": "AGENT_VENTE", "type": "NUMBER" }, { "name": "NUM_EQUIPEMENT", "type": "NUMBER" },
              { "name": "SYSTEMCODE", "type": "NUMBER" }, { "name": "NIVEAU_CORRESPONDANCE", "type": "NUMBER" },
              { "name": "DT_AUTOLASTCHANGE", "type": "DATE" }, { "name": "LB_PRODUCT_LABEL", "type": "NVARCHAR2" }
            ]
          },
          "bricks": [
            {
              "id": "controle_resultat",
              "name": "Résultat",
              "dataType": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "options": [
                { "label": "OK (sans infraction)", "condition": "(c.INFRACTION IS NULL OR c.INFRACTION = 0)" },
                { "label": "KO (avec infraction)", "condition": "(c.INFRACTION IS NOT NULL AND c.INFRACTION <> 0)" }
              ],
              "parameters": []
            },
            {
              "id": "controle_paiement",
              "name": "Paiement",
              "dataType": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "options": [
                { "label": "Payé (OK)", "condition": "c.PAYE = 0" },
                { "label": "Non payé (KO)", "condition": "c.PAYE = 1" }
              ],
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
