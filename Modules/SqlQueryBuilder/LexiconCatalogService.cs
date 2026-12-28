using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Text.Json;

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

            return new LexiconCatalog { Tables = tables };
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("LexiconCatalogService: failed to load sql-lexicon.json.", ex);

            return new LexiconCatalog();
        }
    }

    // Six tables confirmed against ALL_TAB_COLUMNS/ALL_CONS_COLUMNS and real
    // data this session. T_UTILISATEURS is deliberately partial -- only the
    // columns actually confirmed, not the whole table. Column/value
    // descriptions restate the plain meaning of a self-explanatory French
    // field name (NOM, ADRESSE...) or a business rule actually confirmed
    // against real data or the user's own word this session (INFRACTION,
    // PAYE, MODIFIE, FG_EXPORT, ANNULE) -- anywhere else the real meaning
    // isn't confirmed, the description says so rather than guessing a code.
    private const string SeedContent =
        """
        {
          "_comment": "Lexique des tables confirmées contre le vrai schéma Oracle (ALL_TAB_COLUMNS / ALL_CONS_COLUMNS) et, pour certaines colonnes codées, contre de vraies données ou la confirmation directe de l'utilisateur. Chaque table a un id, une table/alias Oracle, une description, ses colonnes (avec, pour les colonnes codées confirmées, leurs valeurs connues), et ses liens vers d'autres tables de ce même lexique -- un lien est rangé du côté de la table qui porte la clé étrangère (réelle ou, si confirmedForeignKey=false, par convention de nommage seulement, sans contrainte déclarée). Ajoutez vos propres tables/colonnes/liens ici une fois confirmés contre le vrai schéma -- ne jamais deviner une colonne, un lien ou un code. Cette clé _comment est ignorée.",
          "tables": [
            {
              "id": "controle",
              "table": "T_CONTROLE",
              "alias": "c",
              "description": "Un contrôle effectué par un agent sur le terrain (vérification d'un titre de transport).",
              "columns": [
                { "name": "CODE_CONTROLE", "type": "NUMBER", "description": "Identifiant du contrôle (clé primaire)." },
                { "name": "CODE_LOCALISATION", "type": "NUMBER", "description": "Localisation du contrôle (FK réelle vers T_LOCALISATION)." },
                { "name": "CODERESULTAT", "type": "NUMBER", "description": "Code résultat du contrôle (voir T_RESULTAT_CTRL) -- valeurs non confirmées ici." },
                { "name": "NUMEROCARTE", "type": "NUMBER", "description": "Numéro de la carte contrôlée." },
                { "name": "TYPECONTROL", "type": "NUMBER", "description": "Type de contrôle (code) -- valeurs non confirmées." },
                { "name": "INFRACTION", "type": "NUMBER", "description": "Indicateur d'infraction -- confirmé contre de vraies données.", "values": [ { "code": "NULL ou 0", "label": "Sans infraction (~98% des contrôles)" }, { "code": "autre", "label": "Avec infraction (code renvoyant à T_INFRACTION.CODE_INFRACTION)" } ] },
                { "name": "MOTIF", "type": "NUMBER", "description": "Motif de l'infraction (code) -- pas de FK déclarée vers T_MOTIF_INFRACTION, valeurs non confirmées." },
                { "name": "NUMINFRACTION", "type": "NUMBER", "description": "Numéro de l'infraction -- pas de FK déclarée, valeurs non confirmées." },
                { "name": "CODE_TITRE", "type": "NUMBER", "description": "Code du titre de transport contrôlé." },
                { "name": "ID_TYPE_CARTE", "type": "NUMBER", "description": "Type de carte contrôlée." },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société (FK réelle vers T_SOCIETE)." },
                { "name": "SERIALPRDT", "type": "NUMBER", "description": "Numéro de série du produit." },
                { "name": "NBPASS", "type": "NUMBER", "description": "Nombre de passages." },
                { "name": "DATE_CTL", "type": "DATE", "description": "Date et heure du contrôle." },
                { "name": "ID_SOCIETE_SESSION", "type": "NUMBER", "description": "Société de la session -- pas de FK déclarée vers T_SESSION." },
                { "name": "ID_SOCIETE_LIGNE", "type": "NUMBER", "description": "Société de la ligne." },
                { "name": "COMPTEUR_TRANSACTION", "type": "NUMBER", "description": "Compteur de transaction." },
                { "name": "NUM_EQUIPEMENT", "type": "NUMBER", "description": "Équipement utilisé pour le contrôle." },
                { "name": "SYSTEMCODE", "type": "NUMBER", "description": "Code système (FK réelle vers T_SYSTEM_CODE)." },
                { "name": "CODE_RESEAU", "type": "NUMBER", "description": "Réseau." },
                { "name": "PAYE", "type": "NUMBER", "description": "Indicateur de paiement -- confirmé par l'utilisateur.", "values": [ { "code": "0", "label": "Payé" }, { "code": "1", "label": "Non payé" } ] },
                { "name": "MODE_REGLEMENT", "type": "NUMBER", "description": "Mode de règlement (code) -- valeurs non confirmées." },
                { "name": "MONTANT_PV", "type": "NUMBER", "description": "Montant du procès-verbal/de l'amende." },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Indicateur de modification -- confirmé par l'utilisateur (convention générale de ce schéma).", "values": [ { "code": "0", "label": "Oui" }, { "code": "1", "label": "Non" } ] },
                { "name": "FG_EXPORT", "type": "NUMBER", "description": "Indicateur d'export -- confirmé par l'utilisateur (convention générale de ce schéma).", "values": [ { "code": "0", "label": "Oui" }, { "code": "1", "label": "Non" } ] },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Horodatage technique de dernière modification." }
              ],
              "links": []
            },
            {
              "id": "detail_controle",
              "table": "T_DETAIL_CONTROLE",
              "alias": "d",
              "description": "Détail d'un contrôle : identité et coordonnées de la personne contrôlée, signatures.",
              "columns": [
                { "name": "ID_DETAIL_CONTROLE", "type": "NUMBER", "description": "Identifiant du détail de contrôle (clé primaire)." },
                { "name": "MATRICULE", "type": "NUMBER", "description": "Matricule de l'agent ayant réalisé le contrôle (saisi directement, pas de FK déclarée vers T_UTILISATEURS)." },
                { "name": "NUMERO_PV", "type": "NUMBER", "description": "Numéro du procès-verbal." },
                { "name": "PARENT_PREVENU", "type": "NUMBER", "description": "Indicateur lié à un prévenu mineur/représenté -- valeurs non confirmées." },
                { "name": "REFUS_SIGNE", "type": "NUMBER", "description": "Indicateur de refus de signature -- valeurs non confirmées." },
                { "name": "NOM", "type": "NVARCHAR2", "description": "Nom de la personne contrôlée." },
                { "name": "PRENOM", "type": "NVARCHAR2", "description": "Prénom de la personne contrôlée." },
                { "name": "DATE_NAISSANCE", "type": "DATE", "description": "Date de naissance de la personne contrôlée." },
                { "name": "LIEU_NAISSANCE", "type": "NVARCHAR2", "description": "Lieu de naissance de la personne contrôlée." },
                { "name": "TYPE_TITRE_IDENTITE", "type": "NUMBER", "description": "Type de pièce d'identité présentée (code) -- valeurs non confirmées." },
                { "name": "PRECISION_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Précision sur la pièce d'identité." },
                { "name": "NUM_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Numéro de la pièce d'identité." },
                { "name": "LIEU_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Lieu d'émission de la pièce d'identité." },
                { "name": "ADRESSE_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Adresse figurant sur la pièce d'identité." },
                { "name": "CP_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Code postal figurant sur la pièce d'identité." },
                { "name": "VILLE_TITRE_IDENTITE", "type": "NVARCHAR2", "description": "Ville figurant sur la pièce d'identité." },
                { "name": "DATE_TITRE_IDENTITE", "type": "DATE", "description": "Date d'émission de la pièce d'identité." },
                { "name": "ADRESSE", "type": "NVARCHAR2", "description": "Adresse déclarée de la personne contrôlée." },
                { "name": "CP", "type": "NVARCHAR2", "description": "Code postal déclaré." },
                { "name": "VILLE", "type": "NVARCHAR2", "description": "Ville déclarée." },
                { "name": "MSG_COMMERCIAL", "type": "NVARCHAR2", "description": "Message commercial affiché/remis lors du contrôle." },
                { "name": "OBSERV_AGENT", "type": "NVARCHAR2", "description": "Observations saisies par l'agent." },
                { "name": "OBSERV_CLIENT", "type": "NVARCHAR2", "description": "Observations de la personne contrôlée." },
                { "name": "SIGNATURE_AGENT", "type": "BLOB", "description": "Signature électronique de l'agent (image)." },
                { "name": "SIGNATURE_CLIENT", "type": "BLOB", "description": "Signature électronique de la personne contrôlée (image)." },
                { "name": "CODE_CONTROLE", "type": "NUMBER", "description": "Contrôle auquel ce détail se rattache (FK réelle vers T_CONTROLE)." },
                { "name": "NUM_TRANSACTION", "type": "NUMBER", "description": "Numéro de transaction associée." },
                { "name": "STATUT", "type": "NUMBER", "description": "Statut du détail de contrôle (code) -- valeurs non confirmées." },
                { "name": "FLAG_EXPORT", "type": "NUMBER", "description": "Indicateur d'export -- valeurs non confirmées (distinct de T_CONTROLE.FG_EXPORT)." },
                { "name": "NUM_EQUIPEMENT_ACK", "type": "NUMBER", "description": "Équipement ayant acquitté la synchronisation." },
                { "name": "SYSTEMCODE_ACK", "type": "NUMBER", "description": "Code système ayant acquitté la synchronisation." },
                { "name": "ID_CIVILITE", "type": "NUMBER", "description": "Civilité de la personne contrôlée (code)." },
                { "name": "NUMERO_TELEPHONE", "type": "NVARCHAR2", "description": "Numéro de téléphone de la personne contrôlée." },
                { "name": "NOM_RESPONSABLE_LEGAL", "type": "NVARCHAR2", "description": "Nom du responsable légal (si mineur)." },
                { "name": "PRENOM_RESPONSABLE_LEGAL", "type": "NVARCHAR2", "description": "Prénom du responsable légal (si mineur)." },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Indicateur de modification -- valeurs non confirmées ici (pas vérifié comme T_CONTROLE.MODIFIE)." },
                { "name": "LB_STREET_NUM", "type": "NVARCHAR2", "description": "Numéro de rue (adresse normalisée)." },
                { "name": "LB_STREET_NAME", "type": "NVARCHAR2", "description": "Nom de rue (adresse normalisée)." },
                { "name": "LB_STREET_NUM_IDEN_TITLE", "type": "NVARCHAR2", "description": "Numéro de rue de la pièce d'identité (adresse normalisée)." },
                { "name": "LB_STREET_NAME_IDEN_TITLE", "type": "NVARCHAR2", "description": "Nom de rue de la pièce d'identité (adresse normalisée)." }
              ],
              "links": [
                { "targetId": "controle", "on": "d.CODE_CONTROLE = c.CODE_CONTROLE", "description": "Contrôle associé", "confirmedForeignKey": true }
              ]
            },
            {
              "id": "session",
              "table": "T_SESSION",
              "alias": "s",
              "description": "Une session de caisse/équipement ouverte par un agent.",
              "columns": [
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Identifiant de la session (clé primaire)." },
                { "name": "HEURE_DATE_OUV", "type": "DATE", "description": "Date et heure d'ouverture de la session." },
                { "name": "HEURE_DATE_FER", "type": "DATE", "description": "Date et heure de fermeture de la session." },
                { "name": "ID_UTILISATEUR", "type": "NUMBER", "description": "Agent ayant ouvert la session -- pas de FK déclarée vers T_UTILISATEURS, lien par convention de nommage." },
                { "name": "CODE_EQUIPEMENT", "type": "NUMBER", "description": "Équipement utilisé pour la session." },
                { "name": "CAISSE", "type": "NUMBER", "description": "Caisse associée à la session." },
                { "name": "ANNULE", "type": "NUMBER", "description": "Montant remboursé sur la session (confirmé par l'utilisateur -- pas un indicateur oui/non, un montant, vraisemblablement signé négativement)." },
                { "name": "CLEDEVISE", "type": "NUMBER", "description": "Clé de devise." },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Indicateur de modification -- valeurs non confirmées ici." },
                { "name": "TYPESESSION", "type": "NUMBER", "description": "Type de session (code) -- valeurs non confirmées." },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société." },
                { "name": "NUM_SERV", "type": "NUMBER", "description": "Numéro de service." },
                { "name": "NUM_SESS", "type": "NUMBER", "description": "Numéro de session." },
                { "name": "ID_DOMAINE", "type": "NUMBER", "description": "Domaine." },
                { "name": "ID_VERSION_GT", "type": "NUMBER", "description": "Version du générateur de titres." },
                { "name": "FILE_NAME", "type": "NVARCHAR2", "description": "Nom du fichier associé à la session." },
                { "name": "ID_VERSION_CRD", "type": "NUMBER", "description": "Version de la carte." },
                { "name": "MODE_SESS_OPEN", "type": "NUMBER", "description": "Mode d'ouverture de la session (code) -- valeurs non confirmées." },
                { "name": "MODE_SESS_CLOSE", "type": "NUMBER", "description": "Mode de fermeture de la session (code) -- valeurs non confirmées." },
                { "name": "DATA_IMPORTE", "type": "NUMBER", "description": "Indicateur de données importées -- valeurs non confirmées." },
                { "name": "MODE_TRANSPORT", "type": "NUMBER", "description": "Mode de transport (code) -- valeurs non confirmées." },
                { "name": "NIVEAU_POLLUTION", "type": "NUMBER", "description": "Niveau de pollution associé (code) -- valeurs non confirmées." },
                { "name": "CODE_EQUIPE", "type": "NUMBER", "description": "Équipe associée à la session." },
                { "name": "DATE_INTEGRATION", "type": "DATE", "description": "Date d'intégration de la session dans le système central." },
                { "name": "P_WEEK_53", "type": "NUMBER", "description": "Indicateur de semaine 53 (calendrier) -- valeurs non confirmées." },
                { "name": "P_WEEK_106", "type": "NUMBER", "description": "Indicateur de semaine 106 (calendrier) -- valeurs non confirmées." },
                { "name": "BLOCK_ID", "type": "NUMBER", "description": "Identifiant de bloc." },
                { "name": "ID_UTILISATEUR2", "type": "NUMBER", "description": "Second agent associé à la session -- rôle non confirmé." },
                { "name": "ID_SOCIETE2", "type": "NUMBER", "description": "Seconde société associée à la session." },
                { "name": "LOCALISATION", "type": "NUMBER", "description": "Localisation de la session." },
                { "name": "CO_EQUIPEMENT", "type": "NUMBER", "description": "Équipement complémentaire." },
                { "name": "CO_LOCALISATION", "type": "NUMBER", "description": "Localisation complémentaire." },
                { "name": "ID_SYSTEM_CODE", "type": "NUMBER", "description": "Code système (FK réelle vers T_SYSTEM_CODE)." },
                { "name": "CO_SERVICE_EXTERNAL_NAME", "type": "NVARCHAR2", "description": "Nom du service externe complémentaire." },
                { "name": "NU_TURNOVER", "type": "NUMBER", "description": "Chiffre d'affaires de la session." },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Horodatage technique de dernière modification." }
              ],
              "links": [
                { "targetId": "utilisateurs", "on": "s.ID_UTILISATEUR = u.ID_UTILISATEUR", "description": "Agent ayant ouvert la session (lien par convention, pas de FK déclarée)", "confirmedForeignKey": false }
              ]
            },
            {
              "id": "utilisateurs",
              "table": "T_UTILISATEURS",
              "alias": "u",
              "description": "Un agent/utilisateur du système -- table partiellement documentée : seules les colonnes liées à l'identification de l'agent ont été confirmées cette session, pas la table complète.",
              "columns": [
                { "name": "ID_UTILISATEUR", "type": "NUMBER", "description": "Identifiant de l'utilisateur/agent (clé primaire)." },
                { "name": "MATRICULE", "type": "NUMBER", "description": "Matricule de l'agent (numérique)." },
                { "name": "NUMBADGE", "type": "NVARCHAR2", "description": "Numéro de badge de l'agent (texte, distinct du matricule)." },
                { "name": "NOM", "type": "NVARCHAR2", "description": "Nom de l'agent." },
                { "name": "PRENOM", "type": "NVARCHAR2", "description": "Prénom de l'agent." },
                { "name": "LOGIN", "type": "NVARCHAR2", "description": "Identifiant de connexion de l'agent." },
                { "name": "ID_CIVILITE", "type": "NUMBER", "description": "Civilité (FK réelle vers T_TITRECIVILITE)." },
                { "name": "ID_LANGUE", "type": "NUMBER", "description": "Langue (FK réelle vers T_LANGUE)." },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société (FK réelle vers T_SOCIETE)." },
                { "name": "ACTIF", "type": "NUMBER", "description": "Indicateur de compte actif -- valeurs non confirmées." },
                { "name": "CONNECTE", "type": "NUMBER", "description": "Indicateur de connexion en cours -- valeurs non confirmées." }
              ],
              "links": []
            },
            {
              "id": "vente",
              "table": "T_VENTE",
              "alias": "v",
              "description": "Une vente -- seulement 7 colonnes confirmées, ce qui est inhabituellement peu pour une table de vente : il n'est pas confirmé si c'est la table de référence pour une vente individuelle, ou si T_CUMUL_VENTE (agrégat par session, non inclus dans ce lexique) est plus pertinent.",
              "columns": [
                { "name": "ID_VENTE", "type": "NUMBER", "description": "Identifiant de la vente (clé primaire)." },
                { "name": "ID_LOCALISATION_TRF", "type": "NUMBER", "description": "Localisation du tarif appliqué." },
                { "name": "ID_CLASSE_LOCALISATION", "type": "NUMBER", "description": "Classe de localisation." },
                { "name": "ID_CLASSE_PRODUIT", "type": "NUMBER", "description": "Classe de produit vendu." },
                { "name": "ID_PRODUIT", "type": "NUMBER", "description": "Produit vendu." },
                { "name": "DATE_AFFECTATION", "type": "DATE", "description": "Date d'affectation/de la vente." },
                { "name": "SIGNATURE", "type": "NUMBER", "description": "Signature numérique/checksum de la vente -- valeurs non confirmées." }
              ],
              "links": []
            },
            {
              "id": "validation",
              "table": "T_TRANSACTION_DELO",
              "alias": "t",
              "description": "Une transaction de validation (passage carte) en mode délégué, rattachée à une session.",
              "columns": [
                { "name": "CODE_TRANSACTION_DELO", "type": "NUMBER", "description": "Identifiant de la transaction déléguée (clé primaire)." },
                { "name": "CODE_SESSION", "type": "NUMBER", "description": "Session associée (FK réelle vers T_SESSION)." },
                { "name": "CODE_PRODUIT", "type": "NUMBER", "description": "Produit concerné par la transaction." },
                { "name": "CODE_TYPE_TRANSACTION", "type": "NUMBER", "description": "Type de transaction (FK réelle vers T_TYPE_TRANSACTION)." },
                { "name": "NBRE_PASS", "type": "NUMBER", "description": "Nombre de passages." },
                { "name": "CLEDEVISE", "type": "NUMBER", "description": "Clé de devise." },
                { "name": "DEST", "type": "NUMBER", "description": "Destination." },
                { "name": "NUM_SERIE", "type": "NUMBER", "description": "Numéro de série." },
                { "name": "MODIFIE", "type": "NUMBER", "description": "Indicateur de modification -- valeurs non confirmées ici." },
                { "name": "CHRONOLOGIE", "type": "NUMBER", "description": "Numéro chronologique de la transaction." },
                { "name": "ID_TYPE_CARTE", "type": "NUMBER", "description": "Type de carte utilisée." },
                { "name": "ID_SOCIETE", "type": "NUMBER", "description": "Société." },
                { "name": "SERIALPRDT", "type": "NUMBER", "description": "Numéro de série du produit." },
                { "name": "DEBIT_PMT", "type": "NUMBER", "description": "Montant débité (paiement)." },
                { "name": "DEBIT_UNITE", "type": "NUMBER", "description": "Débit en unités." },
                { "name": "DEBIT_SECTION", "type": "NUMBER", "description": "Débit en sections tarifaires." },
                { "name": "ID_SOCIETE_AT", "type": "NUMBER", "description": "Société de l'autorité de transport." },
                { "name": "ID_SOCIETE_SESSION", "type": "NUMBER", "description": "Société de la session -- pas de FK déclarée." },
                { "name": "ID_SOCIETE_MISSION", "type": "NUMBER", "description": "Société de la mission." },
                { "name": "DFV_PRODUIT", "type": "NUMBER", "description": "Date de fin de validité du produit." },
                { "name": "SOLDE_RESTANT", "type": "NUMBER", "description": "Solde restant sur la carte après la transaction." },
                { "name": "STATUS_CARTE", "type": "NUMBER", "description": "Statut de la carte (code) -- valeurs non confirmées." },
                { "name": "ID_COMMERCIAL", "type": "NUMBER", "description": "Identifiant commercial." },
                { "name": "COMPTEUR_TRANSACTION", "type": "NUMBER", "description": "Compteur de transaction." },
                { "name": "CODE_RESEAU", "type": "NUMBER", "description": "Réseau." },
                { "name": "NUM_POOLING", "type": "NUMBER", "description": "Numéro de pooling." },
                { "name": "AGENT_VENTE", "type": "NUMBER", "description": "Matricule de l'agent de vente ayant réalisé la transaction." },
                { "name": "NUM_EQUIPEMENT", "type": "NUMBER", "description": "Équipement utilisé." },
                { "name": "SYSTEMCODE", "type": "NUMBER", "description": "Code système (FK réelle vers T_SYSTEM_CODE)." },
                { "name": "NIVEAU_CORRESPONDANCE", "type": "NUMBER", "description": "Niveau de correspondance tarifaire." },
                { "name": "DT_AUTOLASTCHANGE", "type": "DATE", "description": "Horodatage technique de dernière modification." },
                { "name": "LB_PRODUCT_LABEL", "type": "NVARCHAR2", "description": "Libellé du produit." }
              ],
              "links": [
                { "targetId": "session", "on": "t.CODE_SESSION = s.CODE_SESSION", "description": "Session associée", "confirmedForeignKey": true }
              ]
            }
          ]
        }
        """;
}
