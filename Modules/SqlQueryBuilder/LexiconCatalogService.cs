using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Same auto-create + hand-editable pattern as the app's other Config/*.json
// files: seeded with the tables/columns/links confirmed against the real
// schema this session, then meant to be extended by hand as more tables are
// confirmed -- never guessed.
public class LexiconCatalogService
{
    public static string CatalogFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "sql-lexicon.json");

    private static readonly JsonDocumentOptions DocumentOptions =
        new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    // Set once this file's own descriptions have been reset to the current
    // (short) seed text -- see MigrateStaleDescriptions. A file created
    // before that shortening has the old, full-sentence descriptions baked
    // in (e.g. "Un contrôle effectué par un agent sur le terrain...") and
    // nothing else would ever update them, since this file is otherwise
    // only ever seeded once.
    private const string DescriptionsShortenedFlag = "descriptionsShortened";

    // Coded columns confirmed this session, seeded into the app's shared
    // table-viewer-value-labels.json (same file/edit-your-own-copy pattern
    // as every other "value label" in the app, already covered by
    // ConfigExportService) instead of living inside this file -- keyed
    // "TABLE.COLUMN" so they can't collide with that file's other,
    // unrelated bare-field-name keys. Shown as a hover tooltip on the
    // column (see LoadCatalog in the view).
    private static readonly Dictionary<string, Dictionary<string, string>> KnownValueLabels =
        new()
        {
            ["T_CONTROLE.INFRACTION"] =
                new() { ["0"] = "Sans infraction", ["autre"] = "Avec infraction (code T_INFRACTION)" },
            ["T_CONTROLE.PAYE"] = new() { ["0"] = "Payé", ["1"] = "Non payé" },
            ["T_CONTROLE.MODIFIE"] = new() { ["0"] = "Oui", ["1"] = "Non" },
            ["T_CONTROLE.FG_EXPORT"] = new() { ["0"] = "Oui", ["1"] = "Non" },
            ["T_CONTROLE.CODERESULTAT"] = new()
            {
                ["0"] = "OK",
                ["3"] = "Carte périmée",
                ["7"] = "CSC interdite",
                ["16"] = "Ville incompatible",
                ["18"] = "Carte invalidée",
                ["21"] = "Appli invalidée",
                ["32"] = "Titre périmé (correspondance)",
                ["33"] = "Mauvais bus",
                ["34"] = "Ligne erronée",
                ["35"] = "Temps dépassé",
                ["36"] = "Titre périmé",
                ["37"] = "Hors zone",
                ["39"] = "Non validée",
                ["40"] = "Hors trajet",
                ["41"] = "Hors section",
                ["42"] = "Non validée",
                ["43"] = "SCS sans titre",
                ["44"] = "Mauvais sens",
                ["47"] = "Problème intermodal",
                ["48"] = "Déjà contrôlé",
                ["49"] = "Infraction",
            },
            ["T_CONTROLE.TYPECONTROL"] = new()
            {
                ["1"] = "Contrôle - CSC + EMV",
                ["2"] = "Contrôle - Carte magnétique",
                ["3"] = "Contrôle - Ticket papier",
                ["4"] = "Contrôle - Sans titre",
                ["101"] = "Interrogation - CSC + EMV",
                ["102"] = "Interrogation - Carte magnétique",
                ["103"] = "Interrogation - Ticket papier",
                ["104"] = "Interrogation - Sans titre",
            },
            ["T_CONTROLE.MODE_REGLEMENT"] = new()
            {
                ["0"] = "Autre",
                ["1"] = "Espèces",
                ["2"] = "Chèque",
                ["3"] = "Carte bancaire",
                ["4"] = "Bon",
                ["5"] = "Prélèvement automatique",
                ["6"] = "Chèque transport",
                ["7"] = "Chèque service",
                ["8"] = "Offert",
                ["9"] = "A facturer",
                ["16"] = "Bon de caisse",
                ["17"] = "Bon d'échange",
                ["18"] = "Bon voyage",
                ["19"] = "Bon de réduction",
                ["20"] = "Versement préalable",
                ["21"] = "Débit PME",
                ["22"] = "Télé règlement",
                ["29"] = "Carte bancaire en erreur",
                ["30"] = "Ticket préjudice",
            },
            ["T_SESSION_TOTAL.ID_MOYEN_PAIEMENT"] = new()
            {
                ["0"] = "Autre",
                ["1"] = "Espèces",
                ["2"] = "Chèque",
                ["3"] = "Carte bancaire",
                ["4"] = "Bon",
                ["5"] = "Prélèvement automatique",
                ["6"] = "Chèque transport",
                ["7"] = "Chèque service",
                ["8"] = "Offert",
                ["9"] = "A facturer",
                ["16"] = "Bon de caisse",
                ["17"] = "Bon d'échange",
                ["18"] = "Bon voyage",
                ["19"] = "Bon de réduction",
                ["20"] = "Versement préalable",
                ["21"] = "Débit PME",
                ["22"] = "Télé règlement",
                ["29"] = "Carte bancaire en erreur",
                ["30"] = "Ticket préjudice",
            },
            ["T_SESSION.ID_DOMAINE"] = new()
            {
                ["0"] = "Validation",
                ["1"] = "Contrôle",
                ["2"] = "Vente",
                ["3"] = "Distribution",
                ["4"] = "Validation délocalisée",
            },
            ["T_SESSION.TYPESESSION"] = new()
            {
                ["0"] = "Equipement de validation",
                ["1"] = "TPV",
                ["2"] = "PDC",
                ["3"] = "TVM",
                ["4"] = "TPVS",
                ["5"] = "BRC",
                ["6"] = "DARAC",
                ["7"] = "Laborello",
                ["8"] = "Prélèvement",
                ["9"] = "Equipement de validation délocalisée",
                ["10"] = "Sessions DAT",
                ["11"] = "TPV Formation",
                ["12"] = "Webservice Vente",
                ["13"] = "FactDepo",
                ["14"] = "Vente ADV",
                ["15"] = "Test Vente ADV",
                ["16"] = "Maintenance",
                ["17"] = "DAC",
            },
            ["T_TRANSACTION_DELO.CODE_TYPE_TRANSACTION"] = new()
            {
                ["31"] = "1ère montée",
                ["33"] = "1ère montée",
                ["35"] = "1ère montée",
                ["57"] = "1ère montée",
                ["77"] = "1ère montée",
                ["78"] = "1ère montée",
                ["79"] = "1ère montée",
                ["80"] = "1ère montée",
                ["32"] = "Correspondance",
                ["34"] = "Correspondance",
                ["36"] = "Correspondance",
                ["58"] = "Correspondance",
                ["73"] = "Correspondance",
                ["74"] = "Correspondance",
                ["75"] = "Correspondance",
                ["76"] = "Correspondance",
                ["81"] = "Correspondance",
                ["82"] = "Correspondance",
                ["83"] = "Correspondance",
                ["84"] = "Correspondance",
                ["85"] = "Correspondance",
                ["86"] = "Correspondance",
                ["87"] = "Correspondance",
                ["88"] = "Correspondance",
                ["37"] = "Entrée parking",
                ["59"] = "Entrée parking",
                ["61"] = "Entrée parking",
                ["67"] = "Entrée parking",
                ["96"] = "Entrée parking",
                ["98"] = "Entrée parking",
                ["100"] = "Entrée parking",
                ["102"] = "Entrée parking",
                ["38"] = "Sortie parking",
                ["60"] = "Sortie parking",
                ["62"] = "Sortie parking",
                ["68"] = "Sortie parking",
                ["97"] = "Sortie parking",
                ["99"] = "Sortie parking",
                ["101"] = "Sortie parking",
                ["103"] = "Sortie parking",
                ["107"] = "Sortie parking",
                ["39"] = "Descente",
                ["69"] = "Descente",
                ["63"] = "Annulation",
                ["64"] = "Annulation",
                ["65"] = "Annulation",
                ["66"] = "Annulation",
                ["110"] = "Validation avec pénalité",
                ["111"] = "Validation avec pénalité",
                ["112"] = "Lecture carte",
                ["113"] = "Lecture carte",
            },
        };

    public string? LastError { get; private set; }

    public LexiconCatalog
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

        new TableValueLabelsService().ImportEntries(KnownValueLabels);

        try
        {
            var json = File.ReadAllText(filePath);

            using var document = JsonDocument.Parse(json, DocumentOptions);

            if (!document.RootElement.TryGetProperty("tables", out var tablesElement))
            {
                LastError = "The file does not contain a \"tables\" array.";

                return new LexiconCatalog();
            }

            var tables =
                JsonSerializer.Deserialize<List<LexiconTableEntry>>(tablesElement.GetRawText())
                ?? new List<LexiconTableEntry>();

            if (MigrateStaleDescriptions(document, tables))
            {
                WriteTables(document, tables);
            }

            ApplyDescriptionOverrides(tables);

            return new LexiconCatalog { Tables = tables };
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("LexiconCatalogService: failed to load sql-lexicon.json.", ex);

            return new LexiconCatalog();
        }
    }

    // One-time reset of this file's own descriptions to the current seed
    // text, gated by DescriptionsShortenedFlag so it only ever runs once --
    // these descriptions were never meant to be hand-customized here (that
    // moved to the separate, genuinely editable overlay file once this
    // module stopped being brick-based), so there's nothing of the user's
    // own to lose by resetting them.
    private static bool
    MigrateStaleDescriptions(
        JsonDocument document,
        List<LexiconTableEntry> tables)
    {
        if (document.RootElement.TryGetProperty(DescriptionsShortenedFlag, out _))
        {
            return false;
        }

        var defaultById =
            ParseSeedTables().ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var table in tables)
        {
            if (!defaultById.TryGetValue(table.Id, out var defaultTable))
            {
                continue;
            }

            table.Description = defaultTable.Description;

            var defaultColumnsByName =
                defaultTable.Columns.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var column in table.Columns)
            {
                if (defaultColumnsByName.TryGetValue(column.Name, out var defaultColumn))
                {
                    column.Description = defaultColumn.Description;
                }
            }
        }

        return true;
    }

    private static List<LexiconTableEntry>
    ParseSeedTables()
    {
        using var document = JsonDocument.Parse(SeedContent, DocumentOptions);

        return
            JsonSerializer.Deserialize<List<LexiconTableEntry>>(document.RootElement.GetProperty("tables").GetRawText())
            ?? new List<LexiconTableEntry>();
    }

    private static void
    WriteTables(
        JsonDocument originalDocument,
        List<LexiconTableEntry> tables)
    {
        try
        {
            var root = new JsonObject();

            if (originalDocument.RootElement.TryGetProperty("_comment", out var commentElement))
            {
                root["_comment"] = commentElement.GetString();
            }

            root[DescriptionsShortenedFlag] = true;
            root["tables"] = JsonSerializer.SerializeToNode(tables, SerializerOptions);

            File.WriteAllText(CatalogFile, root.ToJsonString(SerializerOptions));
        }
        catch (Exception ex)
        {
            Logger.Error("LexiconCatalogService: failed to migrate stale descriptions.", ex);
        }
    }

    // Overlays the editable titles/descriptions from
    // Config/sql-lexicon-descriptions.json onto this file's own built-in
    // ones -- that file is seeded from `tables` the first time it's read,
    // so the built-in text here always stays the fallback if an override
    // is missing or blank (e.g. a column added to the schema before the
    // descriptions file is updated for it).
    private static void
    ApplyDescriptionOverrides(
        List<LexiconTableEntry> tables)
    {
        var overrides = new LexiconDescriptionsService().Load(tables);

        foreach (var table in tables)
        {
            if (!overrides.TryGetValue(table.Id, out var tableOverride))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(tableOverride.Description))
            {
                table.Description = tableOverride.Description;
            }

            foreach (var column in table.Columns)
            {
                if (tableOverride.Columns.TryGetValue(column.Name, out var columnDescription)
                    && !string.IsNullOrWhiteSpace(columnDescription))
                {
                    column.Description = columnDescription;
                }
            }
        }
    }

    // Six tables confirmed against ALL_TAB_COLUMNS/ALL_CONS_COLUMNS this
    // session. T_UTILISATEURS is deliberately partial -- only the columns
    // actually confirmed, not the whole table. Descriptions are kept short
    // on purpose; where a column's own code values aren't confirmed, that's
    // said directly rather than guessed.
    private const string SeedContent =
        """
        {
          "_comment": "Lexique des tables confirmées contre le vrai schéma Oracle (ALL_TAB_COLUMNS / ALL_CONS_COLUMNS). Chaque table a un id, une table/alias Oracle, une description courte, ses colonnes, et ses liens vers d'autres tables de ce même lexique -- un lien est rangé du côté de la table qui porte la clé étrangère (réelle ou, si confirmedForeignKey=false, par convention de nommage seulement, sans contrainte déclarée). Les valeurs codées connues (ex: PAYE, MODIFIE) vivent dans Config/table-viewer-value-labels.json, pas ici -- voir KnownValueLabels dans LexiconCatalogService. Ajoutez vos propres tables/colonnes/liens ici une fois confirmés contre le vrai schéma -- ne jamais deviner une colonne, un lien ou un code. Cette clé _comment est ignorée.",
          "tables": [
            {
              "id": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "description": "Contrôle",
              "group": "Contrôle",
              "columns": [
                { "name": "CODE_CONTROLE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "CODE_LOCALISATION", "type": "NUMBER", "description": "Localisation" },
                { "name": "CODERESULTAT", "type": "NUMBER", "description": "Code résultat (T_RESULTAT_CTRL)" },
                { "name": "NUMEROCARTE", "type": "NUMBER", "description": "N° carte" },
                { "name": "TYPECONTROL", "type": "NUMBER", "description": "Type de contrôle" },
                { "name": "INFRACTION", "type": "NUMBER", "description": "Infraction" },
                { "name": "MOTIF", "type": "NUMBER", "description": "Motif infraction" },
                { "name": "NUMINFRACTION", "type": "NUMBER", "description": "N° infraction" },
                { "name": "CODE_TITRE", "type": "NUMBER", "description": "Titre de transport" },
                { "name": "ID_TYPE_CARTE", "type": "NUMBER", "description": "Type de carte" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société" },
                { "name": "SERIALPRDT", "type": "NUMBER", "description": "N° série produit" },
                { "name": "NBPASS", "type": "NUMBER", "description": "Nombre de passages" },
                { "name": "DATE_CTL", "type": "DATE", "description": "Date du contrôle" },
                { "name": "ID_SOCIETE_SESSION", "type": "NUMBER", "description": "Société session" },
                { "name": "ID_SOCIETE_LIGNE", "type": "NUMBER", "description": "Société ligne" },
                { "name": "COMPTEUR_TRANSACTION", "type": "NUMBER", "description": "Compteur transaction" },
                { "name": "NUM_EQUIPEMENT", "type": "NUMBER", "description": "Équipement" },
                { "name": "SYSTEMCODE", "type": "NUMBER", "description": "Code système" },
                { "name": "CODE_RESEAU", "type": "NUMBER", "description": "Réseau" },
                { "name": "PAYE", "type": "NUMBER", "description": "Paiement" },
                { "name": "MODE_REGLEMENT", "type": "NUMBER", "description": "Mode de règlement" },
                { "name": "MONTANT_PV", "type": "NUMBER", "description": "Montant amende" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "FG_EXPORT", "type": "NUMBER", "description": "Exporté" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": [
                { "targetId": "localisation", "on": "c.CODE_LOCALISATION = l.CODE_LOCALISATION", "description": "Localisation", "confirmedForeignKey": true },
                { "targetId": "system_code", "on": "c.SYSTEMCODE = sc.ID_SYSTEM_CODE", "description": "Code système", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "detail_controle",
              "table": "T_DETAIL_CONTROLE",
              "alias": "d",
              "description": "Détail contrôle",
              "group": "Contrôle",
              "columns": [
                { "name": "ID_DETAIL_CONTROLE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "MATRICULE", "type": "NUMBER", "description": "Matricule agent" },
                { "name": "NUMERO_PV", "type": "NUMBER", "description": "N° procès-verbal" },
                { "name": "PARENT_PREVENU", "type": "NUMBER", "description": "Mineur/représenté" },
                { "name": "REFUS_SIGNE", "type": "NUMBER", "description": "Refus de signature" },
                { "name": "NOM", "type": "NVARCHAR2", "description": "Nom (personne contrôlée)" },
                { "name": "PRENOM", "type": "NVARCHAR2", "description": "Prénom (personne contrôlée)" },
                { "name": "DATE_NAISSANCE", "type": "DATE", "description": "Date de naissance" },
                { "name": "LIEU_NAISSANCE", "type": "NVARCHAR2", "description": "Lieu de naissance" },
                { "name": "TYPE_TITRE_IDENTITE", "type": "NUMBER", "description": "Type pièce d'identité" },
                { "name": "PRECISION_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Précision pièce d'identité" },
                { "name": "NUM_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "N° pièce d'identité" },
                { "name": "LIEU_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Lieu d'émission pièce" },
                { "name": "ADRESSE_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Adresse (pièce d'identité)" },
                { "name": "CP_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "CP (pièce d'identité)" },
                { "name": "VILLE_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Ville (pièce d'identité)" },
                { "name": "DATE_TITRE_IDENTITE", "type": "DATE", "description": "Date d'émission pièce" },
                { "name": "ADRESSE", "type": "NVARCHAR2", "description": "Adresse déclarée" },
                { "name": "CP", "type": "NVARCHAR2", "description": "Code postal déclaré" },
                { "name": "VILLE", "type": "NVARCHAR2", "description": "Ville déclarée" },
                { "name": "MSG_COMMERCIAL", "type": "NVARCHAR2", "description": "Message commercial" },
                { "name": "OBSERV_AGENT", "type": "NVARCHAR2", "description": "Observations agent" },
                { "name": "OBSERV_CLIENT", "type": "NVARCHAR2", "description": "Observations client" },
                { "name": "SIGNATURE_AGENT", "type": "BLOB", "description": "Signature agent (image)" },
                { "name": "SIGNATURE_CLIENT", "type": "BLOB", "description": "Signature client (image)" },
                { "name": "CODE_CONTROLE", "type": "NUMBER", "description": "Contrôle (FK)" },
                { "name": "NUM_TRANSACTION", "type": "NUMBER", "description": "N° transaction" },
                { "name": "STATUT", "type": "NUMBER", "description": "Statut" },
                { "name": "FLAG_EXPORT", "type": "NUMBER", "description": "Exporté" },
                { "name": "NUM_EQUIPEMENT_ACK", "type": "NUMBER", "description": "Équipement acquittement" },
                { "name": "SYSTEMCODE_ACK", "type": "NUMBER", "description": "Code système acquittement" },
                { "name": "ID_CIVILITE", "type": "NUMBER", "description": "Civilité" },
                { "name": "NUMERO_TELEPHONE", "type": "NVARCHAR2", "description": "Téléphone" },
                { "name": "NOM_RESPONSABLE_LEGAL", "type": "NVARCHAR2", "description": "Nom responsable légal" },
                { "name": "PRENOM_RESPONSABLE_LEGAL", "type": "NVARCHAR2", "description": "Prénom responsable légal" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "LB_STREET_NUM", "type": "NVARCHAR2", "description": "N° rue (normalisé)" },
                { "name": "LB_STREET_NAME", "type": "NVARCHAR2", "description": "Nom rue (normalisé)" },
                { "name": "LB_STREET_NUM_IDEN_TITLE", "type": "NVARCHAR2", "description": "N° rue pièce (normalisé)" },
                { "name": "LB_STREET_NAME_IDEN_TITLE", "type": "NVARCHAR2", "description": "Nom rue pièce (normalisé)" }
              ],
              "links": [
                { "targetId": "controle", "on": "d.CODE_CONTROLE = c.CODE_CONTROLE", "description": "Contrôle", "confirmedForeignKey": true },
                { "targetId": "utilisateurs", "on": "d.MATRICULE = u.MATRICULE", "description": "Agent (lien par nom, pas de FK)", "confirmedForeignKey": false }
              ]
            },
            {
              "id": "session",
              "table": "T_SESSION",
              "alias": "s",
              "description": "Session",
              "group": "Commun",
              "columns": [
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "HEURE_DATE_OUV", "type": "DATE", "description": "Ouverture" },
                { "name": "HEURE_DATE_FER", "type": "DATE", "description": "Fermeture" },
                { "name": "ID_UTILISATEUR", "type": "NUMBER", "description": "Agent (lien par nom, pas de FK)" },
                { "name": "CODE_EQUIPEMENT", "type": "NUMBER", "description": "Équipement" },
                { "name": "CAISSE", "type": "NUMBER", "description": "Caisse" },
                { "name": "ANNULE", "type": "NUMBER", "description": "Montant remboursé" },
                { "name": "CLEDEVISE", "type": "NUMBER", "description": "Clé devise" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "TYPESESSION", "type": "NUMBER", "description": "Type de session" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société" },
                { "name": "NUM_SERV", "type": "NUMBER", "description": "N° service" },
                { "name": "NUM_SESS", "type": "NUMBER", "description": "N° session" },
                { "name": "ID_DOMAINE", "type": "NUMBER", "description": "Domaine" },
                { "name": "ID_VERSION_GT", "type": "NUMBER", "description": "Version générateur titres" },
                { "name": "FILE_NAME", "type": "NVARCHAR2", "description": "Fichier associé" },
                { "name": "ID_VERSION_CRD", "type": "NUMBER", "description": "Version carte" },
                { "name": "MODE_SESS_OPEN", "type": "NUMBER", "description": "Mode d'ouverture" },
                { "name": "MODE_SESS_CLOSE", "type": "NUMBER", "description": "Mode de fermeture" },
                { "name": "DATA_IMPORTE", "type": "NUMBER", "description": "Données importées" },
                { "name": "MODE_TRANSPORT", "type": "NUMBER", "description": "Mode de transport" },
                { "name": "NIVEAU_POLLUTION", "type": "NUMBER", "description": "Niveau de pollution" },
                { "name": "CODE_EQUIPE", "type": "NUMBER", "description": "Équipe" },
                { "name": "DATE_INTEGRATION", "type": "DATE", "description": "Intégration (système central)" },
                { "name": "P_WEEK_53", "type": "NUMBER", "description": "Semaine 53" },
                { "name": "P_WEEK_106", "type": "NUMBER", "description": "Semaine 106" },
                { "name": "BLOCK_ID", "type": "NUMBER", "description": "Bloc" },
                { "name": "ID_UTILISATEUR2", "type": "NUMBER", "description": "Second agent (rôle non confirmé)" },
                { "name": "ID_SOCIETE2", "type": "NUMBER", "description": "Seconde société" },
                { "name": "LOCALISATION", "type": "NUMBER", "description": "Localisation" },
                { "name": "CO_EQUIPEMENT", "type": "NUMBER", "description": "Équipement complémentaire" },
                { "name": "CO_LOCALISATION", "type": "NUMBER", "description": "Localisation complémentaire" },
                { "name": "ID_SYSTEM_CODE", "type": "NUMBER", "description": "Code système (FK)" },
                { "name": "CO_SERVICE_EXTERNAL_NAME", "type": "NVARCHAR2", "description": "Service externe" },
                { "name": "NU_TURNOVER", "type": "NUMBER", "description": "Chiffre d'affaires" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": [
                { "targetId": "utilisateurs", "on": "s.ID_UTILISATEUR = u.ID_UTILISATEUR", "description": "Agent", "confirmedForeignKey": true },
                { "targetId": "system_code", "on": "s.ID_SYSTEM_CODE = sc.ID_SYSTEM_CODE", "description": "Code système", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "utilisateurs",
              "table": "T_UTILISATEURS",
              "alias": "u",
              "description": "Utilisateurs (partiel)",
              "group": "Commun",
              "columns": [
                { "name": "ID_UTILISATEUR", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "MATRICULE", "type": "NUMBER", "description": "Matricule" },
                { "name": "NUMBADGE", "type": "NVARCHAR2", "description": "N° badge" },
                { "name": "NOM", "type": "NVARCHAR2", "description": "Nom" },
                { "name": "PRENOM", "type": "NVARCHAR2", "description": "Prénom" },
                { "name": "LOGIN", "type": "NVARCHAR2", "description": "Identifiant de connexion" },
                { "name": "ID_CIVILITE", "type": "NUMBER", "description": "Civilité (FK)" },
                { "name": "ID_LANGUE", "type": "NUMBER", "description": "Langue (FK)" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société (FK)" },
                { "name": "ACTIF", "type": "NUMBER", "description": "Compte actif" },
                { "name": "CONNECTE", "type": "NUMBER", "description": "Connecté" }
              ],
              "links": [
                { "targetId": "societe", "on": "u.ID_SOCIETE = so.ID_SOCIETE", "description": "Société", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "vente",
              "table": "T_VENTE",
              "alias": "v",
              "description": "Vente (table incertaine -- voir T_CUMUL_VENTE et T_FACTURE)",
              "group": "Vente",
              "columns": [
                { "name": "ID_VENTE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "ID_LOCALISATION_TRF", "type": "NUMBER", "description": "Localisation tarif" },
                { "name": "ID_CLASSE_LOCALISATION", "type": "NUMBER", "description": "Classe localisation" },
                { "name": "ID_CLASSE_PRODUIT", "type": "NUMBER", "description": "Classe produit" },
                { "name": "ID_PRODUIT", "type": "NUMBER", "description": "Produit" },
                { "name": "DATE_AFFECTATION", "type": "DATE", "description": "Date vente" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" }
              ],
              "links": []
            },
            {
              "id": "validation",
              "table": "T_TRANSACTION_DELO",
              "alias": "t",
              "description": "Validation",
              "group": "Validation",
              "columns": [
                { "name": "CODE_TRANSACTION_DELO", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "CODE_PRODUIT", "type": "NUMBER", "description": "Produit" },
                { "name": "CODE_TYPE_TRANSACTION", "type": "NUMBER", "description": "Type de transaction (FK)" },
                { "name": "NBRE_PASS", "type": "NUMBER", "description": "Nombre de passages" },
                { "name": "CLEDEVISE", "type": "NUMBER", "description": "Clé devise" },
                { "name": "DEST", "type": "NUMBER", "description": "Destination" },
                { "name": "NUM_SERIE", "type": "NUMBER", "description": "N° série" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "CHRONOLOGIE", "type": "NUMBER", "description": "N° chronologique" },
                { "name": "ID_TYPE_CARTE", "type": "NUMBER", "description": "Type de carte" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société" },
                { "name": "SERIALPRDT", "type": "NUMBER", "description": "N° série produit" },
                { "name": "DEBIT_PMT", "type": "NUMBER", "description": "Montant débité" },
                { "name": "DEBIT_UNITE", "type": "NUMBER", "description": "Débit (unités)" },
                { "name": "DEBIT_SECTION", "type": "NUMBER", "description": "Débit (sections)" },
                { "name": "ID_SOCIETE_AT", "type": "NUMBER", "description": "Société autorité transport" },
                { "name": "ID_SOCIETE_SESSION", "type": "NUMBER", "description": "Société session (pas de FK)" },
                { "name": "ID_SOCIETE_MISSION", "type": "NUMBER", "description": "Société mission" },
                { "name": "DFV_PRODUIT", "type": "NUMBER", "description": "Fin de validité produit" },
                { "name": "SOLDE_RESTANT", "type": "NUMBER", "description": "Solde restant" },
                { "name": "STATUS_CARTE", "type": "NUMBER", "description": "Statut carte" },
                { "name": "ID_COMMERCIAL", "type": "NUMBER", "description": "Identifiant commercial" },
                { "name": "COMPTEUR_TRANSACTION", "type": "NUMBER", "description": "Compteur transaction" },
                { "name": "CODE_RESEAU", "type": "NUMBER", "description": "Réseau" },
                { "name": "NUM_POOLING", "type": "NUMBER", "description": "N° pooling" },
                { "name": "AGENT_VENTE", "type": "NUMBER", "description": "Matricule agent de vente" },
                { "name": "NUM_EQUIPEMENT", "type": "NUMBER", "description": "Équipement" },
                { "name": "SYSTEMCODE", "type": "NUMBER", "description": "Code système (FK)" },
                { "name": "NIVEAU_CORRESPONDANCE", "type": "NUMBER", "description": "Niveau correspondance" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" },
                { "name": "LB_PRODUCT_LABEL", "type": "NVARCHAR2", "description": "Libellé produit" }
              ],
              "links": [
                { "targetId": "session", "on": "t.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true },
                { "targetId": "system_code", "on": "t.SYSTEMCODE = sc.ID_SYSTEM_CODE", "description": "Code système", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "facture",
              "table": "T_FACTURE",
              "alias": "f",
              "description": "Vente (facture)",
              "group": "Vente",
              "columns": [
                { "name": "ID_FACTURE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "NUMERO_FACTURE", "type": "NUMBER", "description": "N° facture" },
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "CLEDEVISE", "type": "NUMBER", "description": "Clé devise" },
                { "name": "DEBIT", "type": "NUMBER", "description": "Montant débité" },
                { "name": "DATE_FACTURE", "type": "DATE", "description": "Date facture" },
                { "name": "ID_PAYEUR", "type": "NUMBER", "description": "Payeur" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "DUREE_VENTE", "type": "NUMBER", "description": "Durée vente" },
                { "name": "DATE_INTEGRATION", "type": "DATE", "description": "Date intégration" },
                { "name": "P_WEEK_53", "type": "NUMBER", "description": "Semaine 53" },
                { "name": "RAPPORT_TEMPS", "type": "NUMBER", "description": "Rapport temps" },
                { "name": "NU_TURNOVER", "type": "NUMBER", "description": "Chiffre d'affaires" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" },
                { "name": "LB_RECEIPT_UNIQUE_ID", "type": "NVARCHAR2", "description": "Identifiant unique reçu" },
                { "name": "NU_TOTAL_VAT_AMOUNT", "type": "NUMBER", "description": "Montant TVA total" },
                { "name": "CO_SHOPPINGCART_HASH", "type": "NVARCHAR2", "description": "Hash panier" }
              ],
              "links": [
                { "targetId": "session", "on": "f.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "cumul_controle",
              "table": "T_CUMUL_CONTROLE",
              "alias": "cc",
              "description": "Cumul contrôle (par session)",
              "group": "Contrôle",
              "columns": [
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "TYPECONTROL", "type": "NUMBER", "description": "Type de contrôle" },
                { "name": "CODERESULTAT", "type": "NUMBER", "description": "Code résultat" },
                { "name": "LIGNE", "type": "NUMBER", "description": "Ligne" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société" },
                { "name": "NBRE_PASS", "type": "NUMBER", "description": "Nombre de passages" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" }
              ],
              "links": [
                { "targetId": "session", "on": "cc.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "cumul_vente",
              "table": "T_CUMUL_VENTE",
              "alias": "cv",
              "description": "Cumul vente (par session)",
              "group": "Vente",
              "columns": [
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "CODE_TYPE_OPERATION", "type": "NUMBER", "description": "Type d'opération" },
                { "name": "CLEDEVISE", "type": "NUMBER", "description": "Clé devise" },
                { "name": "ID_SOCIETE_PRODUIT", "type": "NUMBER", "description": "Société produit" },
                { "name": "NBRE_PASS", "type": "NUMBER", "description": "Nombre de passages" },
                { "name": "PRIX", "type": "NUMBER", "description": "Prix" },
                { "name": "QUANTITE", "type": "NUMBER", "description": "Quantité" },
                { "name": "P_WEEK_53", "type": "NUMBER", "description": "Semaine 53" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" }
              ],
              "links": [
                { "targetId": "session", "on": "cv.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "mission",
              "table": "T_MISSION",
              "alias": "m",
              "description": "Mission (course embarquée)",
              "group": "Topologie",
              "columns": [
                { "name": "CODE_MIS", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "NUM_MISS", "type": "NUMBER", "description": "N° mission" },
                { "name": "NUM_LIG", "type": "NUMBER", "description": "N° ligne" },
                { "name": "SENS", "type": "NUMBER", "description": "Sens" },
                { "name": "HEURE_OUV", "type": "DATE", "description": "Heure ouverture" },
                { "name": "HEURE_FER", "type": "DATE", "description": "Heure fermeture" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société" },
                { "name": "NUM_CHAINAGE_SAE", "type": "NUMBER", "description": "N° chaînage SAE" },
                { "name": "NUMERO_SAE", "type": "NUMBER", "description": "N° SAE" },
                { "name": "NUM_SERVICE_MATERIEL_SAE", "type": "NVARCHAR2", "description": "N° service matériel SAE" },
                { "name": "P_WEEK_53", "type": "NUMBER", "description": "Semaine 53" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": [
                { "targetId": "session", "on": "m.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "session_total",
              "table": "T_SESSION_TOTAL",
              "alias": "st",
              "description": "Totaux session (par moyen de paiement)",
              "group": "Vente",
              "columns": [
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "ID_MOYEN_PAIEMENT", "type": "NUMBER", "description": "Moyen de paiement (T_MOYEN_PAIEMENT)" },
                { "name": "TOTAL_PRECEDENT", "type": "NUMBER", "description": "Total précédent" },
                { "name": "TOTAL_COURANT", "type": "NUMBER", "description": "Total courant" }
              ],
              "links": [
                { "targetId": "session", "on": "st.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "localisation",
              "table": "T_LOCALISATION",
              "alias": "l",
              "description": "Localisation (arrêt du contrôle/session)",
              "group": "Contrôle",
              "columns": [
                { "name": "CODE_LOCALISATION", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session (FK)" },
                { "name": "DATE_LOCALISATION", "type": "DATE", "description": "Date localisation" },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société" },
                { "name": "VEHICULE", "type": "NUMBER", "description": "N° véhicule" },
                { "name": "COURSE", "type": "NUMBER", "description": "N° course" },
                { "name": "ID_SOCIETE_LIGNE", "type": "NUMBER", "description": "Société ligne" },
                { "name": "LIGNE", "type": "NUMBER", "description": "Ligne" },
                { "name": "SENS", "type": "NUMBER", "description": "Sens" },
                { "name": "ARRET", "type": "NUMBER", "description": "Arrêt" },
                { "name": "MODESAISIE", "type": "NUMBER", "description": "Mode de saisie" },
                { "name": "ID_SOCIETE_ARRET", "type": "NUMBER", "description": "Société arrêt" },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Modifié" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "NU_AT", "type": "NUMBER", "description": "N° AT" }
              ],
              "links": [
                { "targetId": "session", "on": "l.CODE_SESSION = s.CODE_SESSION", "description": "Session", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "system_code",
              "table": "T_SYSTEM_CODE",
              "alias": "sc",
              "description": "Code système (équipement)",
              "group": "Commun",
              "columns": [
                { "name": "ID_SYSTEM_CODE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "ID_TYPEEQUIPEMENT", "type": "NUMBER", "description": "Type d'équipement" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": []
            },
            {
              "id": "societe",
              "table": "T_SOCIETE",
              "alias": "so",
              "description": "Société (exploitant/réseau)",
              "group": "Commun",
              "columns": [
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "REPERTOIRE", "type": "NVARCHAR2", "description": "Répertoire" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "CODE_VILLE", "type": "NUMBER", "description": "Code ville" },
                { "name": "ID_SOCIETE_TOPOLOGIE", "type": "NUMBER", "description": "Société topologie" },
                { "name": "CODEAO", "type": "NVARCHAR2", "description": "Code AO" },
                { "name": "ID_SBI", "type": "NUMBER", "description": "Identifiant SBI" },
                { "name": "EMETTEUR_AUTORISE", "type": "NUMBER", "description": "Émetteur autorisé" },
                { "name": "KID_BSC", "type": "NUMBER", "description": "Identifiant BSC" },
                { "name": "CODE_RESEAU", "type": "NUMBER", "description": "Réseau" },
                { "name": "ID_MODE_AFFICH_LIB_ARRET", "type": "NUMBER", "description": "Mode affichage libellé arrêt" },
                { "name": "NOM_COURT", "type": "NVARCHAR2", "description": "Nom court" },
                { "name": "CO_CULTURE_INFO", "type": "NVARCHAR2", "description": "Culture/locale" },
                { "name": "ID_EMV_COMPANY", "type": "NUMBER", "description": "Société EMV" },
                { "name": "LB_COMMERCIAL", "type": "NVARCHAR2", "description": "Libellé commercial" },
                { "name": "FG_IS_A_MAIN_NETWORK", "type": "NUMBER", "description": "Réseau principal" },
                { "name": "ID_DIRECT_DEBIT_COMPANY", "type": "NUMBER", "description": "Société prélèvement" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": []
            },
            {
              "id": "ligne",
              "table": "GL",
              "alias": "gl",
              "description": "Topologie -- Ligne",
              "group": "Topologie",
              "columns": [
                { "name": "CLEGL", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "CAT_LIGNE", "type": "NUMBER", "description": "Catégorie de ligne" },
                { "name": "NUMERO", "type": "NVARCHAR2", "description": "Numéro" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "CIRCULAIRE", "type": "NUMBER", "description": "Ligne circulaire" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "REFSOCIETE", "type": "NUMBER", "description": "Société (FK)" },
                { "name": "ILE", "type": "NUMBER", "description": "Île (zone)" },
                { "name": "SE", "type": "NUMBER", "description": "Secteur" },
                { "name": "RESEAU", "type": "NUMBER", "description": "Réseau" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "CODEAO", "type": "NVARCHAR2", "description": "Code AO" },
                { "name": "UNITE_EXPLOITATION", "type": "NVARCHAR2", "description": "Unité d'exploitation" },
                { "name": "NOM_LONG_LIGNE", "type": "NVARCHAR2", "description": "Nom long" },
                { "name": "DEZONEE", "type": "NUMBER", "description": "Dézonée" },
                { "name": "COULEUR", "type": "NUMBER", "description": "Couleur" },
                { "name": "NOM_LIGNE_SAE", "type": "NVARCHAR2", "description": "Nom ligne (SAE)" },
                { "name": "TYPE", "type": "NUMBER", "description": "Type (FK)" },
                { "name": "EST_LIGNE_VIRTUELLE", "type": "NUMBER", "description": "Ligne virtuelle" },
                { "name": "LB_INFORMATION", "type": "NVARCHAR2", "description": "Information" },
                { "name": "CO_EXTERNAL", "type": "NVARCHAR2", "description": "Référence externe" },
                { "name": "CO_REFERENCE_SAE", "type": "NVARCHAR2", "description": "Référence SAE" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" },
                { "name": "FG_IS_ON_DEMAND_TRANSIT_LINE", "type": "NUMBER", "description": "Transport à la demande" }
              ],
              "links": [
                { "targetId": "societe", "on": "gl.REFSOCIETE = so.ID_SOCIETE", "description": "Société", "confirmedForeignKey": true },
                { "targetId": "type_ligne", "on": "gl.TYPE = tl.CO_TYPE_LINE", "description": "Type de ligne", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "arret_tarifaire",
              "table": "AT",
              "alias": "at",
              "description": "Topologie -- Arrêt tarifaire",
              "group": "Topologie",
              "columns": [
                { "name": "CLEAT", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "REFZO", "type": "NUMBER", "description": "Zone (FK)" },
                { "name": "NUMERO", "type": "NVARCHAR2", "description": "Numéro" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "NOM_LONG_AT", "type": "NVARCHAR2", "description": "Nom long" },
                { "name": "NUM_AT_SAE", "type": "NVARCHAR2", "description": "Numéro (SAE)" },
                { "name": "LB_INFORMATION", "type": "NVARCHAR2", "description": "Information" },
                { "name": "CO_EXTERNAL", "type": "NVARCHAR2", "description": "Référence externe" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": [
                { "targetId": "zone", "on": "at.REFZO = zo.CLEZO", "description": "Zone", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "arret_logique",
              "table": "AL",
              "alias": "al",
              "description": "Topologie -- Arrêt logique",
              "group": "Topologie",
              "columns": [
                { "name": "CLEAL", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "REFAT", "type": "NUMBER", "description": "Arrêt tarifaire (FK)" },
                { "name": "NUMERO", "type": "NVARCHAR2", "description": "Numéro" },
                { "name": "NOMCOURT", "type": "NVARCHAR2", "description": "Nom court" },
                { "name": "NOMLONG", "type": "NVARCHAR2", "description": "Nom long" },
                { "name": "COORD_X", "type": "NUMBER", "description": "Coordonnée X" },
                { "name": "COORD_Y", "type": "NUMBER", "description": "Coordonnée Y" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "ID_NIVEAU_AL", "type": "NUMBER", "description": "Niveau d'accès" },
                { "name": "ID_ACCESSIBILITE_AL", "type": "NUMBER", "description": "Accessibilité" },
                { "name": "RESERVE_AL", "type": "NUMBER", "description": "Réservé" },
                { "name": "COMPLEMENT_AL", "type": "NVARCHAR2", "description": "Complément" },
                { "name": "TYPE", "type": "NUMBER", "description": "Type (FK)" },
                { "name": "CO_EXTERNAL", "type": "NVARCHAR2", "description": "Référence externe" },
                { "name": "CO_REFERENCE_SAE", "type": "NVARCHAR2", "description": "Référence SAE" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": [
                { "targetId": "arret_tarifaire", "on": "al.REFAT = at.CLEAT", "description": "Arrêt tarifaire", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "zone",
              "table": "ZO",
              "alias": "zo",
              "description": "Topologie -- Zone",
              "group": "Topologie",
              "columns": [
                { "name": "CLEZO", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "TEMPS", "type": "NUMBER", "description": "Temps" },
                { "name": "NUMERO", "type": "NVARCHAR2", "description": "Numéro" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "ZONESAUTORISEES", "type": "NVARCHAR2", "description": "Zones autorisées" },
                { "name": "ID_BASSIN", "type": "NUMBER", "description": "Bassin" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "EST_TRUNK", "type": "NUMBER", "description": "Zone trunk" },
                { "name": "NUMAT_LOCAL_ZONE", "type": "NUMBER", "description": "Arrêt local (zone)" },
                { "name": "NUMAT_TRUNK_ZONE", "type": "NUMBER", "description": "Arrêt trunk (zone)" },
                { "name": "CODE_LIGNE_LIE", "type": "NVARCHAR2", "description": "Ligne liée" },
                { "name": "CO_EXTERNAL", "type": "NVARCHAR2", "description": "Référence externe" }
              ],
              "links": []
            },
            {
              "id": "course",
              "table": "CO",
              "alias": "co",
              "description": "Topologie -- Course",
              "group": "Topologie",
              "columns": [
                { "name": "CLECO", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "REFGL", "type": "NUMBER", "description": "Ligne (FK)" },
                { "name": "REFITINERAIRE", "type": "NUMBER", "description": "Itinéraire (FK)" },
                { "name": "NUMEROCOURSE", "type": "NVARCHAR2", "description": "N° course" },
                { "name": "SENS", "type": "NUMBER", "description": "Sens" },
                { "name": "MASQUEJO", "type": "NVARCHAR2", "description": "Masque jours" },
                { "name": "MASQUECA", "type": "NVARCHAR2", "description": "Masque calendaire" },
                { "name": "HEUREDEPART", "type": "NUMBER", "description": "Heure départ" },
                { "name": "DISTANCE", "type": "NUMBER", "description": "Distance" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "DATEDEBUT", "type": "DATE", "description": "Date début" },
                { "name": "REFDATEDEBUT", "type": "NUMBER", "description": "Date début (FK calendrier)" },
                { "name": "DATEFIN", "type": "DATE", "description": "Date fin" },
                { "name": "REFDATEFIN", "type": "NUMBER", "description": "Date fin (FK calendrier)" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "REFEXCLUSIONCOURSE", "type": "NUMBER", "description": "Exclusion course" },
                { "name": "CODE_GIROUETTE", "type": "NVARCHAR2", "description": "Code girouette" },
                { "name": "EST_REFERENCE", "type": "NUMBER", "description": "Référence" },
                { "name": "COMPLEMENT_COURSE", "type": "NVARCHAR2", "description": "Complément" },
                { "name": "CO_CONTRACT_NUMBER", "type": "NVARCHAR2", "description": "N° contrat" },
                { "name": "LB_TRIP_DESCRIPTION", "type": "NVARCHAR2", "description": "Description" },
                { "name": "NU_END_HOUR_TRIP_MINUTE", "type": "NUMBER", "description": "Heure fin (minutes)" },
                { "name": "CO_EXTERNAL", "type": "NVARCHAR2", "description": "Référence externe" },
                { "name": "CO_REFERENCE_SAE", "type": "NVARCHAR2", "description": "Référence SAE" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": [
                { "targetId": "ligne", "on": "co.REFGL = gl.CLEGL", "description": "Ligne", "confirmedForeignKey": true },
                { "targetId": "itineraire", "on": "co.REFITINERAIRE = it.CLEITINERAIRE", "description": "Itinéraire", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "correspondance_ligne",
              "table": "LI",
              "alias": "li",
              "description": "Topologie -- Correspondance de ligne",
              "group": "Topologie",
              "columns": [
                { "name": "CLELI", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "REFGL", "type": "NUMBER", "description": "Ligne (FK)" },
                { "name": "REFAR", "type": "NUMBER", "description": "Arrêt" },
                { "name": "RANG", "type": "NUMBER", "description": "Rang" },
                { "name": "OLDREFAL", "type": "NUMBER", "description": "Ancien arrêt logique" },
                { "name": "OLDRANG", "type": "NUMBER", "description": "Ancien rang" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" }
              ],
              "links": [
                { "targetId": "ligne", "on": "li.REFGL = gl.CLEGL", "description": "Ligne", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "topologie_application",
              "table": "RAD",
              "alias": "rad",
              "description": "Topologie -- Statut de diffusion/application",
              "group": "Topologie",
              "columns": [
                { "name": "CLERAD", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "DATECREATION", "type": "DATE", "description": "Date création" },
                { "name": "DATEMODIFICATION", "type": "DATE", "description": "Date modification" },
                { "name": "COMMENTAIRE", "type": "NVARCHAR2", "description": "Commentaire" },
                { "name": "STATUT", "type": "NUMBER", "description": "Statut" },
                { "name": "PROGRES", "type": "NVARCHAR2", "description": "Progression" },
                { "name": "REFRAD_TOPOLOGIE", "type": "NUMBER", "description": "Topologie liée" },
                { "name": "DT_APPLICATION_DATE", "type": "DATE", "description": "Date d'application" },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": []
            },
            {
              "id": "itineraire",
              "table": "ITINERAIRES",
              "alias": "it",
              "description": "Topologie -- Itinéraire",
              "group": "Topologie",
              "columns": [
                { "name": "CLEITINERAIRE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "DISTANCETH", "type": "NUMBER", "description": "Distance théorique" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "CODEAO", "type": "NVARCHAR2", "description": "Code AO" },
                { "name": "EST_REFERENCE", "type": "NUMBER", "description": "Référence" },
                { "name": "REFGL", "type": "NUMBER", "description": "Ligne (FK)" },
                { "name": "COMMENTAIRE_TRACKING_POINT", "type": "NVARCHAR2", "description": "Commentaire tracé" },
                { "name": "SERVICE_TYPE_ID", "type": "NUMBER", "description": "Type de service" },
                { "name": "TIME_DURATION", "type": "NUMBER", "description": "Durée" },
                { "name": "CO_EXTERNAL", "type": "NVARCHAR2", "description": "Référence externe" }
              ],
              "links": [
                { "targetId": "ligne", "on": "it.REFGL = gl.CLEGL", "description": "Ligne", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "trajet",
              "table": "TRAJET",
              "alias": "tj",
              "description": "Topologie -- Trajet (séquence d'arrêts)",
              "group": "Topologie",
              "columns": [
                { "name": "CLETRAJET", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "REFITINERAIRE", "type": "NUMBER", "description": "Itinéraire (FK)" },
                { "name": "REFAL", "type": "NUMBER", "description": "Arrêt logique (FK)" },
                { "name": "RANG", "type": "NUMBER", "description": "Rang" },
                { "name": "DELTAHEURE", "type": "NUMBER", "description": "Décalage horaire" },
                { "name": "IS_ARRET_PREF", "type": "NUMBER", "description": "Arrêt préférentiel" },
                { "name": "DELTADISTANCE", "type": "NUMBER", "description": "Décalage distance" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" }
              ],
              "links": [
                { "targetId": "arret_logique", "on": "tj.REFAL = al.CLEAL", "description": "Arrêt logique", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "tracking_point",
              "table": "T_TRACKING_POINT",
              "alias": "tp",
              "description": "Topologie -- Point de tracé GPS",
              "group": "Topologie",
              "columns": [
                { "name": "IDTRACKINGPOINT", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "REFIDITINERAIRE", "type": "NUMBER", "description": "Itinéraire (FK)" },
                { "name": "REFIDALAVT", "type": "NUMBER", "description": "Arrêt logique avant (FK)" },
                { "name": "REFIDALAP", "type": "NUMBER", "description": "Arrêt logique après (FK)" },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature/checksum" },
                { "name": "ID_VERSION", "type": "NUMBER", "description": "Version" },
                { "name": "RANG", "type": "NUMBER", "description": "Rang" },
                { "name": "COORD_X", "type": "NUMBER", "description": "Coordonnée X" },
                { "name": "COORD_Y", "type": "NUMBER", "description": "Coordonnée Y" }
              ],
              "links": [
                { "targetId": "arret_logique", "on": "tp.REFIDALAVT = al.CLEAL", "description": "Arrêt logique avant", "confirmedForeignKey": true },
                { "targetId": "arret_logique", "on": "tp.REFIDALAP = al.CLEAL", "description": "Arrêt logique après", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "type_vehicule",
              "table": "T_TYPE_VEHICULE",
              "alias": "tv",
              "description": "Topologie -- Type de véhicule",
              "group": "Topologie",
              "columns": [
                { "name": "ID_TYPE_VEHICULE", "type": "NUMBER", "description": "Identifiant (PK)" },
                { "name": "LIBELLE", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "BITMAP_VALUE", "type": "NUMBER", "description": "Valeur bitmap" }
              ],
              "links": []
            },
            {
              "id": "type_arret_physique",
              "table": "TR_TYPE_PHYS_STOP",
              "alias": "tps",
              "description": "Topologie -- Type d'arrêt physique",
              "group": "Topologie",
              "columns": [
                { "name": "CO_TYPE_PHYS_STOP", "type": "NVARCHAR2", "description": "Identifiant (PK)" },
                { "name": "LB_TYPE_PHYS_STOP_DEFAULT", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "DT_LAST_UPDATE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": []
            },
            {
              "id": "type_ligne",
              "table": "TR_TYPE_LINE",
              "alias": "tl",
              "description": "Topologie -- Type de ligne",
              "group": "Topologie",
              "columns": [
                { "name": "CO_TYPE_LINE", "type": "NVARCHAR2", "description": "Identifiant (PK)" },
                { "name": "LB_LINE_DEFAULT", "type": "NVARCHAR2", "description": "Libellé" },
                { "name": "DT_LAST_UPDATE", "type": "DATE", "description": "Dernière modif. (technique)" }
              ],
              "links": []
            }
          ]
        }
        """;
}
