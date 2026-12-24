using KubaToolKit.Modules.Architecture;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Shared.Services;

// Lets the team rewrite what a card or an arrow in the Architecture module
// displays ("Terminaux", "WS Vente", "UD Manager", "Webhook"...) without
// going through code -- edit this JSON file and hit the refresh button (or
// switch views) to see it. Same auto-create + seed-merge pattern as
// ConfigFieldDescriptionsService: the seed only fills in a key the user's
// file doesn't already have, so a hand-edited value is never overwritten,
// and a future app update's new card or arrow still reaches an existing
// installation on its next load. A card is keyed by its own id; an arrow
// is keyed "from->to" (ArchitectureView.EdgeLabelKey).
public class ArchitectureCardLabelsService
{
    public static string LabelsFile =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "architecture-card-labels.json");

    private static readonly JsonDocumentOptions DocumentOptions =
        new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public string? LastError { get; private set; }

    public Dictionary<string, string> Load()
    {
        LastError = null;

        var filePath = LabelsFile;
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
        else
        {
            MergeNewSeedEntries(filePath);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            if (ParseObjectTolerant(File.ReadAllText(filePath)) is not JsonObject root)
            {
                LastError = "The file does not contain a valid JSON object.";

                return result;
            }

            foreach (var (name, value) in root)
            {
                if (name == "_comment" || value == null)
                {
                    continue;
                }

                result[name] = value.ToString();
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;

            Logger.Error("ArchitectureCardLabelsService: failed to load architecture-card-labels.json.", ex);
        }

        return result;
    }

    // Two editors racing to save this file -- the app writing a new key
    // in the background while a text editor still has an older copy open
    // -- can leave the same property twice in the JSON object. JsonNode's
    // own Parse builds its JsonObject with Add, which throws
    // ArgumentException the moment it meets the second occurrence,
    // wiping out everything a card and every panel showed from that
    // point on. JsonDocument doesn't validate uniqueness at all, so
    // walking its raw properties and assigning each one by indexer --
    // instead of Add -- naturally keeps the last occurrence, the same
    // "newest write wins" a human would expect from two saves of the
    // same key.
    private static JsonObject?
    ParseObjectTolerant(
        string json)
    {
        using var document = JsonDocument.Parse(json, DocumentOptions);

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var result = new JsonObject();

        foreach (var property in document.RootElement.EnumerateObject())
        {
            result[property.Name] = JsonNode.Parse(property.Value.GetRawText());
        }

        return result;
    }

    // The seed file only lists what shipped with the app, and
    // deliberately skips whole views on purpose (see SeedContent's
    // comment on the SIL view) or simply hasn't caught up yet with a
    // node/edge added since the user's file was first created; the
    // ":title"/":description" keys that override the right-hand panel
    // are left out of the seed altogether, for every node, not just new
    // ones. Either way, that key has nothing to find and edit. Called
    // with the view currently on screen, this adds every one of its
    // nodes' and edges' own keys, AND every one of those nodes'
    // ":title"/":description" panel keys (for whichever node currently
    // has a Descriptions entry), pre-filled with what is currently
    // shown, the moment someone opens the file from there -- not just
    // the single node whose panel happens to be open. A key the user
    // already has -- custom or previously seeded -- is never touched.
    public void
    EnsureViewKeys(
        ArchDiagram view)
    {
        var filePath = LabelsFile;

        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            if (ParseObjectTolerant(File.ReadAllText(filePath)) is not JsonObject root)
            {
                return;
            }

            var changed = false;

            foreach (var node in view.Nodes)
            {
                if (!root.ContainsKey(node.Id))
                {
                    root[node.Id] = node.Label;
                    changed = true;
                }

                if (!ArchitectureData.Descriptions.TryGetValue(node.Id, out var description))
                {
                    continue;
                }

                var titleKey = node.Id + ":title";
                var descriptionKey = node.Id + ":description";

                if (!root.ContainsKey(titleKey))
                {
                    root[titleKey] = description.Title;
                    changed = true;
                }

                if (!root.ContainsKey(descriptionKey))
                {
                    root[descriptionKey] = description.Text;
                    changed = true;
                }
            }

            foreach (var edge in view.Edges)
            {
                var key = $"{edge.From}->{edge.To}";

                if (!root.ContainsKey(key))
                {
                    root[key] = edge.Label ?? "";
                    changed = true;
                }
            }

            if (changed)
            {
                File.WriteAllText(
                    filePath,
                    root.ToJsonString(
                        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ArchitectureCardLabelsService: failed to add view keys.", ex);
        }
    }

    // Brings in a colleague's custom card/arrow/panel labels from an
    // exported config bundle (ConfigExportService), the same way
    // MergeNewSeedEntries brings in the app's own new defaults: only a key
    // this file doesn't already have is added, so an existing custom
    // label -- yours or a seeded default -- is never overwritten. Returns
    // how many keys were actually added, for the import summary.
    public int
    ImportEntries(
        IReadOnlyDictionary<string, string> incoming)
    {
        if (incoming.Count == 0)
        {
            return 0;
        }

        var filePath = LabelsFile;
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
            if (ParseObjectTolerant(File.ReadAllText(filePath)) is not JsonObject root)
            {
                return 0;
            }

            var imported = 0;

            foreach (var (key, value) in incoming)
            {
                if (key == "_comment" || root.ContainsKey(key))
                {
                    continue;
                }

                root[key] = value;
                imported++;
            }

            if (imported > 0)
            {
                File.WriteAllText(
                    filePath,
                    root.ToJsonString(
                        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            }

            return imported;
        }
        catch (Exception ex)
        {
            Logger.Error("ArchitectureCardLabelsService: failed to import entries.", ex);

            return 0;
        }
    }

    private static void
    MergeNewSeedEntries(
        string filePath)
    {
        try
        {
            if (ParseObjectTolerant(File.ReadAllText(filePath)) is not JsonObject existingRoot)
            {
                return;
            }

            if (JsonNode.Parse(SeedContent) is not JsonObject seedRoot)
            {
                return;
            }

            var changed = false;

            foreach (var (name, value) in seedRoot)
            {
                if (name == "_comment" || existingRoot.ContainsKey(name))
                {
                    continue;
                }

                existingRoot[name] = value?.DeepClone();
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(
                    filePath,
                    existingRoot.ToJsonString(
                        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ArchitectureCardLabelsService: failed to merge new seed entries.", ex);
        }
    }

    // One entry per card id, across the general, udm, nexum, kubapay,
    // analytic, cch and wsvente
    // diagrams (sil's are deliberately left unseeded -- see below).
    // "\n" marks a manual line break. Keep these in sync with
    // ArchitectureData's own compiled-in defaults -- this seed only fills
    // in what a user's file is missing, so the defaults still apply
    // immediately on a fresh install even before this file is read.
    private const string SeedContent =
        """
        {
          "_comment": "Texte affiché sur chaque carte et chaque flèche du module Architecture. Clé = identifiant de la carte, \"origine->destination\" pour une flèche, \"identifiant:title\" pour remplacer le titre du panneau de droite, ou \"identifiant:description\" pour remplacer son paragraphe explicatif (ex. \"udmanager:title\", \"udmanager:description\"). Valeur = texte (utiliser \n pour un retour à la ligne). Modifier et enregistrer suffit, pas besoin de recompiler (bouton refresh). Cette clé _comment est ignorée.",
          "terminaux": "Terminaux\nPAX, EMB, TPV, EMV",
          "api_sales": "API Sales\n(panier, vente)",
          "wsvente": "WebServices (legacy)\nVente, GDS, Customer...",
          "nexum": "Nexum",
          "nexumint": "NexumIntegration\n(AWS)",
          "udmanager": "UD Manager",
          "pipeline_bulk": "Bulk",
          "pipeline_sil": "SIL",
          "pipeline_lgt": "Logitran (LGT)",
          "analytic": "Analytic → Redshift\n→ QuickSight",
          "fraud": "Fraud",
          "kubapay": "KubaPay\nContract · Finance · WebHook · Titan · CCH · Compensation",
          "udm_sources": "Terminaux / Nexum /\nWS Vente",
          "udm_apigw": "API Gateway\nDataIntegration(-Private)-API",
          "udm_lambda": "Lambda\nfn-udmanager-api",
          "udm_s3in": "S3\ndatalake/In",
          "udm_sqs": "SQS\nsqs-udmanager-in",
          "udm_ecs": "ECS ecs-udmanager\nValidations → Dédoublonnage (DynamoDB) → Consolidation (+ KubaCache)",
          "udm_error": "S3 datalake/error/{automatic|manual}",
          "udm_archive": "S3 datalake/archive/{Tenant}/{Company}/{Date}",
          "udm_lambda_s3tosqs": "Lambda\nfn-udmanager-s3tosqs",
          "udm_archive_in": "S3\ndatalake/archive/In",
          "ni_src": "Nexum\n(webhook)",
          "ni_lfc": "Lambda\nValid.FileCreationApi",
          "ni_s3in": "S3\nnexumintegration/In",
          "ni_s2sproc": "Lambda\nS3ToSQS-Processing",
          "ni_sqsproc": "SQS\nsqs-processing",
          "ni_valproc": "Lambda\nValidation.Processing",
          "ni_ko": "S3 KO\n(hors période, titre invalide…)",
          "ni_relay": "Relais S3 → SQS\n(sending)",
          "ni_valsend": "Lambda\nValid.Sending",
          "ni_udm": "UD Manager",
          "ni_topo_import": "Import topologie\n(HASTUS → BRIO)",
          "ni_push_kubacache": "Kubacache\n(régénération)",
          "ni_push_gtfsexport": "StepFunction\nGtfsExport-Generator",
          "ni_push_generator": "StepFunction\nNexumIntegration-Generator",
          "ni_push_gtfssync": "Lambda\nGtfsSync-NexumIntegration",
          "ni_push_areasync": "Lambda\nAreaSync-NexumIntegration",
          "ni_push_faresync": "Lambda\nFareSettingsUpdate-NexumIntegration",
          "ni_push_disengagesync": "Lambda\nDisengagementSync-NexumIntegration",
          "ni_push_nexum": "Nexum",
          "kp_financial": "S3 financialdomain\nOrder / Validation",
          "kp_contract": "Domaine Contract\n(API + PostgreSQL)",
          "kp_sbi": "SBI",
          "kp_sdh": "SDH",
          "kp_webhook": "WebHook\nDynamoDB Webhook-Event / -Subscription",
          "kp_cch": "CCH",
          "kp_titan": "Titan",
          "kp_titan_pdc": "PDC\n(PV émis)",
          "kp_titan_concentrateur": "Concentrateur\npublic",
          "kp_titan_flow": "Serveur\nFLOW",
          "kp_titan_s3": "S3\nintégration",
          "kp_titan_lambda": "Lambda\nFraudDomain-StartImportExport",
          "kp_compensation": "Compensation",
          "kp_interopbroker": "interopBroker\n(ABT)",
          "kp_mticket": "M-Ticket\n(MobeePass)",
          "kp_ubi": "UBI",
          "an_firehose": "Kinesis Firehose\n(un flux par type d'UD)",
          "an_s3": "S3\nfichiers Parquet (par tenant)",
          "an_cgm": "T_SOCIETE_VISU\n→ cloisonnement CGM",
          "an_glue": "AWS Glue\nparquet2redshift_domain / _order_domain",
          "an_redshift": "Redshift <env>-redshift-reporting\nschéma analytics",
          "an_quicksight": "QuickSight\n(catalogue de tableaux de bord)",
          "an_kubaview_etl": "Intégration Zero-ETL\n(KubaView.ETL)",
          "an_kubaview_redshift": "Redshift <env>-redshift-reporting\nbase kubaview",
          "an_kubaview_quicksight": "QuickSight\nKubaView (rapports sur mesure)",
          "cch_aurora": "Aurora PostgreSQL\ncch-prd-aurora-pgsql-cch",
          "cch_ezyness": "eZyness\n(Banque Postale)",
          "cch_glue": "AWS Glue\ncch_dimensions / _distributions_facts…",
          "cch_redshift": "Redshift kp-prd-redshift-reporting\nschéma cch_prod_reporting",
          "cch_quicksight": "QuickSight\nrapports de répartition par tenant",
          "wv_wsvente": "WS Vente\n(webservice IIS, COM)",
          "wv_tpv": "TPV",
          "wv_sdd": "SDD\n(exécutable, Flow Server)",
          "wv_prepare": "Prepare+",
          "wv_udmanager": "UD Manager",
          "wv_tpvs": "TPVS",
          "wv_pdc": "PDC\n(contrôle)",
          "wv_emb": "EMB\n(pupitres, valideurs)",
          "gds_localisation": "Localisation\n(personne ou équipement)",
          "gds_ws": "WS GDS\n(webservice IIS, serveur APP)",
          "gds_sbi": "SBI\n(T_MOUVEMENT, T_MOUVEMENT_COMPLEXE)",
          "wsc_tpv": "TPV",
          "wsc_ws": "WS Customer\n(webservice IIS, COM, REST + SOAP)",
          "wsc_local": "Service local TPV\n(société/agent, billettique)",
          "wsc_sbi": "SBI\n(fiche client)",
          "wsm_tpv": "TPV",
          "wsm_ws": "WS Media\n(webservice IIS, COM)",
          "wsm_sbi": "SBI\n(CRD, CRDCZONE, LISTENOIRE)",
          "wsa_tpv": "TPV",
          "wsa_ga": "WS GA\n(webservice IIS, COM)",
          "wsa_sbi": "SBI\n(login, mot de passe)",
          "wsa_ldap": "Annuaire LDAP\n(partition dédiée)",
          "wpa_client": "Client externe\n(remote top-up)",
          "wpa_api": "WS PublicAPI\n(webservice IIS, COM, REST)",
          "wpa_backend": "Webservices legacy\n(Customer, Media, FCA...)",
          "wq_vente": "WS Vente\n(vente mobile)",
          "wq_tiers": "Tierce partie\n(génération du QR)",
          "wq_qrv": "WS QRV\n(webservice IIS, COM)",
          "wq_sbi": "SBI\n(ticket QR, statut, buffer)",
          "pp_sdd": "SDD\n(exécutable, Flow Server)",
          "pp_emb": "EMB\n(pupitres, valideurs)",
          "pp_prepare": "Prepare+\n(DATA_IN\\TPV, DATA_IN\\EMB)",
          "pp_udm_s3": "S3 UD Manager\ndatalake/In",
          "pp_bulk": "Bulk\n(IC, postpaiement, supervision)",
          "pdc_device": "PDC\n(contrôle)",
          "pdc_prepare": "Prepare+",
          "pdc_udmanager": "UD Manager",
          "pdc_fraud": "Fraud",
          "pdc_fraud_export": "S3\nreporting-export-data",
          "fi_sns": "SNS\ntopic-core-domain-inspection",
          "fi_validator": "Lambda\nFraudDomain-UDValidator",
          "fi_s3backup": "S3\nfrauddomain-inspection\n(IncomingData)",
          "fi_consumer": "Lambda\nFraudDomain-UDConsumer",
          "fi_survey": "Survey\n(ignoré)",
          "fi_errors": "SQS\nfrauddomain-Inspection-errors",
          "fi_aurora": "Aurora\n(base Fraud)",
          "fv_s3": "S3 financialdomain\nValidation",
          "fv_validator": "Lambda\nValidationValidator",
          "fv_integration": "Lambda\nValidationIntegrationOperation",
          "fv_eventsender": "Lambda\nValidationEventSender",
          "fv_webhook": "WebHook",
          "fv_err_validator": "Erreur\n(ValidatorError → Fail)",
          "fv_err_integration": "Erreur\n(IntegrationOperationError → Fail)",
          "fv_err_eventsender": "Erreur\n(EventSenderError → Fail)",
          "fo_s3": "S3 financialdomain\nOrder",
          "fo_validator": "Lambda\nOrderValidator",
          "fo_integration": "Lambda\nOrderIntegrationOperation",
          "fo_eventsender": "Lambda\nOrderEventSender",
          "fo_webhook": "WebHook",
          "fo_err_validator": "Erreur\n(ValidatorError → Fail)",
          "fo_err_integration": "Erreur\n(IntegrationOperationError → Fail)",
          "fo_err_eventsender": "Erreur\n(EventSenderError → Fail)",
          "pdc_concentrateur": "Concentrateur\npublic",
          "pdc_flow": "Serveur\nFLOW",
          "pdc_s3": "S3\nintégration",
          "pdc_lambda": "Lambda\nFraudDomain-StartImportExport",
          "pdc_titan": "Titan",
          "eo_embarque": "Équipement\nEMV (eO)",
          "eo_littlepay": "LittlePay",
          "eo_ksi_in": "KSI — in\n(ECS)",
          "eo_sqs_in": "SQS entrée",
          "eo_core": "eO\n(enrichissement, voyage, tarif)",
          "eo_sqs_out": "SQS sortie",
          "eo_ksi_out": "KSI — out\n(ECS)",
          "eo_error": "SQS erreur",
          "eo_udm": "UD Manager",
          "dat_s3_config": "S3\ndevices-project-config",
          "dat_settings_api": "Kuba.Tvm.Settings.Api\n(local)",
          "dat_front": "Kuba.Tvm.Front\n(Chromium + webapp Angular)",
          "dat_sale_api": "Kuba API Sale\n(CreateOrder)",
          "dat_device_api": "Kuba.Tvm.Device.Api\n(local)",
          "dat_peripherals": "Périphériques\n(SDK Sigma + lecteur direct)",
          "terminaux->api_sales": "Ventes / validations / contrôles",
          "wsvente->udmanager": "Flux legacy (JSON/XML)",
          "nexum->nexumint": "Webhook",
          "nexumint->nexum": "Topologie / tarifs / zones / débrayage",
          "nexumint->udmanager": "Validation",
          "udmanager->pipeline_bulk": "Extraction UD (legacy)",
          "udmanager->analytic": "Extraction Analytic (majoritaire)",
          "udmanager->fraud": "SNS",
          "nexum->kubapay": "Distribution / Customer / Media (API)",
          "pipeline_lgt->kubapay": "→ KubaPay",
          "udm_ecs->udm_error": "KO",
          "udm_ecs->udm_archive": "OK",
          "udm_lambda_s3tosqs->udm_sqs": "relecture (replay)",
          "ni_valproc->ni_ko": "KO",
          "ni_valproc->ni_relay": "OK",
          "ni_push_kubacache->ni_push_gtfsexport": "EventBridge (LaunchGtfsExportEventType)",
          "ni_push_gtfsexport->ni_push_generator": "EventBridge (LaunchNexumSynchronizationEventType)",
          "kp_financial->kp_webhook": "order.received / validation.received",
          "kp_contract->kp_financial": "ID contrat (sync vente ↔ contrat)",
          "kp_contract->kp_sbi": "référentiel (médias, CBT routier)",
          "kp_contract->kp_sdh": "référentiel ferré",
          "kp_sdh->kp_financial": "vente Ferré (webhook SDH)",
          "kp_webhook->kp_cch": "CchIntegration (Lambda)",
          "kp_webhook->kp_titan": "Titan vente",
          "kp_mticket->kp_interopbroker": "vente / validation",
          "kp_interopbroker->kp_mticket": "diffusion (webhook)",
          "kp_mticket->kp_cch": "connexion directe (recettes)",
          "ni_push_generator->ni_push_gtfssync": "topologie",
          "ni_push_generator->ni_push_areasync": "zones",
          "ni_push_generator->ni_push_faresync": "gamme tarifaire",
          "ni_push_generator->ni_push_disengagesync": "débrayage",
          "cch_aurora->cch_ezyness": "ventilation (CB)",
          "cch_aurora->cch_glue": "répartition",
          "wv_tpv->wv_wsvente": "vente (≤2303)",
          "wv_wsvente->wv_prepare": "XML",
          "wv_wsvente->wv_udmanager": "JSON (option NewUdManager)",
          "wv_tpv->wv_sdd": "accusés, image carte, alarmes",
          "wv_sdd->wv_tpv": "gamme tarifaire, paramétrage",
          "wv_sdd->wv_prepare": "XML (image carte, alarmes)",
          "wv_prepare->wv_sdd": "VPC (CSV, intégration dédiée)",
          "wv_prepare->wv_udmanager": "UD vente / UD Control",
          "wv_tpvs->wv_prepare": "UD vente (direct)",
          "wv_pdc->wv_prepare": "stats de contrôle",
          "wv_emb->wv_prepare": "DATA_IN\\EMB",
          "wsc_tpv->wsc_ws": "recherche / lecture / modif. client",
          "wsc_tpv->wsc_local": "société / agent / billettique",
          "wsc_ws->wsc_sbi": "fiche client (SBI)",
          "wsm_tpv->wsm_ws": "porteur, attribution, création, liste noire",
          "wsm_ws->wsm_sbi": "CRD, CRDCZONE, LISTENOIRE",
          "wsa_tpv->wsa_ga": "login, mot de passe",
          "wsa_ga->wsa_sbi": "vérification login/mot de passe",
          "wsa_ga->wsa_ldap": "rôles → droits (web méthodes)",
          "wpa_client->wpa_api": "OAuth2 (token + appels REST)",
          "wpa_api->wpa_backend": "Customer, Media, FCA (REST)",
          "wq_vente->wq_qrv": "création + statut ticket QR",
          "wq_tiers->wq_qrv": "validation (génère le QR)",
          "wq_qrv->wq_sbi": "ticket QR, statut, buffer crypté",
          "pp_sdd->pp_prepare": "DATA_IN\\TPV",
          "pp_emb->pp_prepare": "DATA_IN\\EMB",
          "pp_prepare->pp_udm_s3": "flat Val/Vte/Ctl/Stop/Service",
          "pp_prepare->pp_bulk": "IC, postpaiement, supervision",
          "gds_localisation->gds_ws": "approvisionnement, mouvement, inventaire",
          "gds_ws->gds_localisation": "état des stocks, bordereau",
          "gds_ws->gds_sbi": "T_MOUVEMENT, T_MOUVEMENT_COMPLEXE",
          "pdc_device->pdc_prepare": "stats de contrôle",
          "pdc_prepare->pdc_udmanager": "UD Control (PV, infractions)",
          "pdc_udmanager->pdc_fraud": "SNS",
          "pdc_fraud->pdc_fraud_export": "export PostgreSQL → S3",
          "fi_validator->fi_s3backup": "copie brute (toujours)",
          "fi_validator->fi_consumer": "Success",
          "fi_validator->fi_survey": "Survey",
          "fi_validator->fi_errors": "défaut (statut invalide)",
          "fi_consumer->fi_aurora": "OK",
          "fi_consumer->fi_errors": "échec Aurora",
          "fv_eventsender->fv_webhook": "validation.received",
          "fv_validator->fv_err_validator": "échec (retries épuisés)",
          "fv_integration->fv_err_integration": "échec (retries épuisés)",
          "fv_eventsender->fv_err_eventsender": "échec (retries épuisés)",
          "fo_eventsender->fo_webhook": "order.received",
          "fo_validator->fo_err_validator": "échec (retries épuisés)",
          "fo_integration->fo_err_integration": "échec (retries épuisés)",
          "fo_eventsender->fo_err_eventsender": "échec (retries épuisés)",
          "pdc_device->pdc_concentrateur": "PV (SFTP)",
          "pdc_s3->pdc_lambda": "déclenche",
          "pdc_lambda->pdc_titan": "StartImportExport",
          "an_glue->an_redshift": "J+1",
          "an_kubaview_etl->an_kubaview_redshift": "0-ETL",
          "eo_embarque->eo_littlepay": "tap EMV (carte bancaire sans contact)",
          "eo_littlepay->eo_ksi_in": "webhook transaction_received (HMAC)",
          "eo_ksi_in->eo_error": "signature invalide",
          "eo_sqs_in->eo_core": "QueueService",
          "eo_core->eo_sqs_out": "QueueServiceOut",
          "eo_core->eo_udm": "UD validation (DataIntegrationPrivate-API)",
          "eo_ksi_out->eo_littlepay": "tap valorisé (tarif calculé)",
          "dat_settings_api->dat_front": "config locale (install, multi-tenant)",
          "dat_front->dat_sale_api": "CreateOrder (vente ABT)",
          "dat_sale_api->dat_front": "ticket (contenu logique)",
          "dat_front->dat_device_api": "affichage, impression",
          "dat_peripherals->dat_front": "événements (SignalR) : tap, retrait carte…"
        }
        """;
}
