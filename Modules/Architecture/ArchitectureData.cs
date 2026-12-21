namespace KubaToolKit.Modules.Architecture;

// Categorizes a node for coloring purposes only (left accent stripe + tinted
// fill) -- not a domain model, just the handful of "kinds of box" the
// diagram distinguishes.
public enum ArchCategory
{
    Source,
    Nexum,
    Integration,
    Hub,
    Pipeline,
    Report,
    Fraud,
    KubaPay
}

public sealed class ArchNode
{
    public required string Id { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
    public required double W { get; init; }
    public required double H { get; init; }
    public required ArchCategory Cat { get; init; }

    // "\n" marks a manual line break (short multi-line labels read better
    // than relying on word-wrap alone at these box widths).
    public required string Label { get; init; }

    // Key into ArchitectureData.Views: this node opens onto a more detailed
    // sub-diagram (e.g. "UD Manager" -> its AWS pipeline).
    public string? Detail { get; init; }
}

public sealed class ArchEdge
{
    public required string From { get; init; }
    public required string To { get; init; }

    // An orthogonal polyline (every real link in the source diagram is
    // H/V elbow-routed) -- rendered as a PathGeometry, arrowhead at the
    // last point, direction taken from the final segment.
    public required IReadOnlyList<(double X, double Y)> Points { get; init; }

    public string? Label { get; init; }
    public double LabelX { get; init; }
    public double LabelY { get; init; }
    public bool Dashed { get; init; }
}

public sealed class ArchDiagram
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required double W { get; init; }
    public required double H { get; init; }
    public required IReadOnlyList<ArchNode> Nodes { get; init; }
    public required IReadOnlyList<ArchEdge> Edges { get; init; }
}

public sealed class ArchDescription
{
    public required ArchCategory Cat { get; init; }
    public required string Title { get; init; }
    public required string Text { get; init; }
    public string? Detail { get; init; }
}

// One step of a guided journey. "Via" narrates the edge/transition that
// led into this step (shown in the panel as "via ...").
public sealed class ArchJourneyStep
{
    public required string View { get; init; }
    public required string NodeId { get; init; }
    public string? Via { get; init; }
}

public sealed class ArchJourney
{
    public required string Title { get; init; }
    public required IReadOnlyList<ArchJourneyStep> Steps { get; init; }
}

public sealed class ArchJourneyOption
{
    public required string Key { get; init; }
    public required string Label { get; init; }
}

// Static content for the Architecture module: three diagrams (the general
// map, and two AWS-level drill-downs), their node descriptions, and the
// curated guided journeys that walk across them. Based on Confluence
// (KP-Nexum APIs, NexumIntegration, configurations PAX) and the Lucidchart
// "Cycle de vie d'une UD Vente_Validation_Contrôle" -- validated as a
// clickable mockup with the team before being built here.
public static class ArchitectureData
{
    public const string GeneralViewKey = "general";

    public static readonly IReadOnlyDictionary<ArchCategory, string> CategoryLabels = new Dictionary<ArchCategory, string>
    {
        [ArchCategory.Source] = "Source (terminal)",
        [ArchCategory.Nexum] = "Nexum",
        [ArchCategory.Integration] = "Intégration AWS",
        [ArchCategory.Hub] = "Hub central",
        [ArchCategory.Pipeline] = "Pipeline legacy",
        [ArchCategory.Report] = "Reporting",
        [ArchCategory.Fraud] = "Fraude / erreur",
        [ArchCategory.KubaPay] = "KubaPay"
    };

    public static readonly IReadOnlyDictionary<string, string> DefaultSelection = new Dictionary<string, string>
    {
        ["general"] = "udmanager",
        ["udm"] = "udm_ecs",
        ["nexum"] = "ni_valproc"
    };

    public static readonly IReadOnlyList<ArchJourneyOption> JourneyOptions = new List<ArchJourneyOption>
    {
        new() { Key = "terminal", Label = "Terminaux (vente / validation / contrôle)" },
        new() { Key = "nexum", Label = "Nexum (validation CBT)" },
        new() { Key = "udmanager", Label = "UD Manager (donnée consolidée)" }
    };

    private static ArchDiagram BuildGeneral() => new()
    {
        Key = "general",
        Title = "Vue générale",
        W = 1340,
        H = 600,
        Nodes = new List<ArchNode>
        {
            new() { Id = "terminaux", X = 20, Y = 20, W = 200, H = 90, Cat = ArchCategory.Source, Label = "Terminaux\nPAX (PDC · TPVS · PDVV), EMB, TPV, eO" },
            new() { Id = "wsvente", X = 20, Y = 130, W = 200, H = 90, Cat = ArchCategory.Source, Label = "WS Vente\n(legacy)" },
            new() { Id = "nexum", X = 20, Y = 240, W = 200, H = 90, Cat = ArchCategory.Nexum, Label = "Nexum" },
            new() { Id = "nexumint", X = 340, Y = 230, W = 180, H = 110, Cat = ArchCategory.Integration, Label = "NexumIntegration\n(AWS)", Detail = "nexum" },
            new() { Id = "udmanager", X = 600, Y = 150, W = 190, H = 250, Cat = ArchCategory.Hub, Label = "UD Manager", Detail = "udm" },
            new() { Id = "pipeline", X = 990, Y = 150, W = 260, H = 80, Cat = ArchCategory.Pipeline, Label = "Prepare+ → Bulk → SIL\n→ LGT" },
            new() { Id = "analytic", X = 990, Y = 235, W = 260, H = 80, Cat = ArchCategory.Report, Label = "Analytic → Redshift\n→ QuickSight" },
            new() { Id = "fraud", X = 990, Y = 320, W = 260, H = 80, Cat = ArchCategory.Fraud, Label = "Fraud" },
            new() { Id = "kubapay", X = 330, Y = 460, W = 420, H = 110, Cat = ArchCategory.KubaPay, Label = "KubaPay\nContract · Finance · WebHook · Titan · CCH · Compensation" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "terminaux", To = "udmanager", Points = Pts((220,65),(560,65),(560,190),(600,190)), Label = "Ventes / validations / contrôles", LabelX = 390, LabelY = 55 },
            new() { From = "wsvente", To = "udmanager", Points = Pts((220,175),(568,175),(568,330),(600,330)), Label = "Flux legacy (JSON/XML)", LabelX = 394, LabelY = 165 },
            new() { From = "nexum", To = "nexumint", Points = Pts((220,270),(340,270)), Label = "Webhook validation", LabelX = 280, LabelY = 255 },
            new() { From = "nexumint", To = "nexum", Points = Pts((340,300),(220,300)), Label = "Topologie / tarifs / zones / débrayage", LabelX = 280, LabelY = 318 },
            new() { From = "nexumint", To = "udmanager", Points = Pts((520,285),(560,285),(560,275),(600,275)), Label = "Validation consolidée", LabelX = 560, LabelY = 220 },
            new() { From = "udmanager", To = "pipeline", Points = Pts((790,190),(990,190)), Label = "Extraction UD", LabelX = 890, LabelY = 180 },
            new() { From = "udmanager", To = "analytic", Points = Pts((790,275),(990,275)), Label = "Extraction Analytic (Kinesis)", LabelX = 890, LabelY = 265 },
            new() { From = "udmanager", To = "fraud", Points = Pts((790,360),(990,360)), Label = "SNS", LabelX = 890, LabelY = 350 },
            new() { From = "nexum", To = "kubapay", Points = Pts((120,330),(120,445),(480,445),(480,460)), Label = "Distribution / Customer / Media (API)", LabelX = 300, LabelY = 435 },
            new() { From = "pipeline", To = "kubapay", Points = Pts((1120,230),(1300,230),(1300,520),(750,520)), Dashed = true, Label = "Session complète → visible dans KubaPay", LabelX = 1300, LabelY = 378 }
        }
    };

    private static ArchDiagram BuildUdm() => new()
    {
        Key = "udm",
        Title = "UD Manager — détail AWS",
        W = 1400,
        H = 420,
        Nodes = new List<ArchNode>
        {
            new() { Id = "udm_sources", X = 20, Y = 150, W = 160, H = 100, Cat = ArchCategory.Source, Label = "Terminaux / Nexum /\nWS Vente" },
            new() { Id = "udm_apigw", X = 230, Y = 150, W = 180, H = 100, Cat = ArchCategory.Integration, Label = "API Gateway\nDataIntegration(-Private)-API" },
            new() { Id = "udm_lambda", X = 460, Y = 150, W = 170, H = 100, Cat = ArchCategory.Integration, Label = "Lambda\nfn-udmanager-api" },
            new() { Id = "udm_s3in", X = 680, Y = 150, W = 150, H = 100, Cat = ArchCategory.Integration, Label = "S3\ndatalake/In" },
            new() { Id = "udm_sqs", X = 880, Y = 150, W = 150, H = 100, Cat = ArchCategory.Integration, Label = "SQS\nsqs-udmanager-in" },
            new() { Id = "udm_ecs", X = 1080, Y = 110, W = 280, H = 180, Cat = ArchCategory.Hub, Label = "ECS ecs-udmanager\nDédoublonnage (DynamoDB) → Validations → Consolidation (+ KubaCache)" },
            new() { Id = "udm_error", X = 1080, Y = 10, W = 280, H = 80, Cat = ArchCategory.Fraud, Label = "S3 datalake/error/{automatic|manual}" },
            new() { Id = "udm_archive", X = 1080, Y = 320, W = 280, H = 80, Cat = ArchCategory.Report, Label = "S3 datalake/archive/{Tenant}/{Company}/{Date}" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "udm_sources", To = "udm_apigw", Points = Pts((180,200),(230,200)) },
            new() { From = "udm_apigw", To = "udm_lambda", Points = Pts((410,200),(460,200)) },
            new() { From = "udm_lambda", To = "udm_s3in", Points = Pts((630,200),(680,200)) },
            new() { From = "udm_s3in", To = "udm_sqs", Points = Pts((830,200),(880,200)) },
            new() { From = "udm_sqs", To = "udm_ecs", Points = Pts((1030,200),(1080,200)), Label = "déclenche", LabelX = 1055, LabelY = 188 },
            new() { From = "udm_ecs", To = "udm_error", Points = Pts((1220,110),(1220,90)), Label = "KO", LabelX = 1235, LabelY = 98 },
            new() { From = "udm_ecs", To = "udm_archive", Points = Pts((1220,290),(1220,320)), Label = "OK", LabelX = 1235, LabelY = 303 },
            new() { From = "udm_error", To = "udm_sqs", Points = Pts((1360,50),(1390,50),(1390,130),(955,130),(955,150)), Dashed = true, Label = "retry (Lambda, EventBridge 6h)", LabelX = 1390, LabelY = 90 }
        }
    };

    private static ArchDiagram BuildNexum() => new()
    {
        Key = "nexum",
        Title = "NexumIntegration — détail AWS",
        W = 1870,
        H = 320,
        Nodes = new List<ArchNode>
        {
            new() { Id = "ni_src", X = 20, Y = 110, W = 150, H = 100, Cat = ArchCategory.Nexum, Label = "Nexum\n(webhook)" },
            new() { Id = "ni_lfc", X = 190, Y = 110, W = 190, H = 100, Cat = ArchCategory.Integration, Label = "Lambda\nValid.FileCreationApi" },
            new() { Id = "ni_s3in", X = 400, Y = 110, W = 150, H = 100, Cat = ArchCategory.Integration, Label = "S3\nnexumintegration/In" },
            new() { Id = "ni_s2sproc", X = 570, Y = 110, W = 190, H = 100, Cat = ArchCategory.Integration, Label = "Lambda\nS3ToSQS-Processing" },
            new() { Id = "ni_sqsproc", X = 780, Y = 110, W = 150, H = 100, Cat = ArchCategory.Integration, Label = "SQS\nsqs-processing" },
            new() { Id = "ni_valproc", X = 950, Y = 110, W = 210, H = 100, Cat = ArchCategory.Integration, Label = "Lambda\nValidation.Processing" },
            new() { Id = "ni_ko", X = 950, Y = 10, W = 210, H = 70, Cat = ArchCategory.Fraud, Label = "S3 KO\n(hors période, titre invalide…)" },
            new() { Id = "ni_relay", X = 1180, Y = 110, W = 220, H = 100, Cat = ArchCategory.Integration, Label = "Relais S3 → SQS\n(sending)" },
            new() { Id = "ni_valsend", X = 1420, Y = 110, W = 210, H = 100, Cat = ArchCategory.Integration, Label = "Lambda\nValid.Sending" },
            new() { Id = "ni_udm", X = 1650, Y = 110, W = 200, H = 100, Cat = ArchCategory.Hub, Label = "UD Manager" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "ni_src", To = "ni_lfc", Points = Pts((170,160),(190,160)) },
            new() { From = "ni_lfc", To = "ni_s3in", Points = Pts((380,160),(400,160)) },
            new() { From = "ni_s3in", To = "ni_s2sproc", Points = Pts((550,160),(570,160)) },
            new() { From = "ni_s2sproc", To = "ni_sqsproc", Points = Pts((760,160),(780,160)) },
            new() { From = "ni_sqsproc", To = "ni_valproc", Points = Pts((930,160),(950,160)) },
            new() { From = "ni_valproc", To = "ni_ko", Points = Pts((1055,110),(1055,80)), Label = "KO", LabelX = 1070, LabelY = 95 },
            new() { From = "ni_valproc", To = "ni_relay", Points = Pts((1160,160),(1180,160)), Label = "OK", LabelX = 1170, LabelY = 148 },
            new() { From = "ni_relay", To = "ni_valsend", Points = Pts((1400,160),(1420,160)) },
            new() { From = "ni_valsend", To = "ni_udm", Points = Pts((1630,160),(1650,160)) }
        }
    };

    public static readonly IReadOnlyDictionary<string, ArchDiagram> Views = new Dictionary<string, ArchDiagram>
    {
        ["general"] = BuildGeneral(),
        ["udm"] = BuildUdm(),
        ["nexum"] = BuildNexum()
    };

    public static readonly IReadOnlyDictionary<string, ArchDescription> Descriptions = new Dictionary<string, ArchDescription>
    {
        ["terminaux"] = new() { Cat = ArchCategory.Source, Title = "Terminaux", Text = "PAX (PDC, TPVS, PDVV), EMB, TPV, eO : les équipements à bord ou en guichet qui génèrent les ventes, validations et contrôles — les « UD » (unités de données). Chaque UD part en JSON vers UD Manager." },
        ["wsvente"] = new() { Cat = ArchCategory.Source, Title = "WS Vente (legacy)", Text = "Ancien webservice de vente, encore utilisé sur certains déploiements historiques. Transmet lui aussi ses UD vers UD Manager, en parallèle du flux terminaux plus récent." },
        ["nexum"] = new() { Cat = ArchCategory.Nexum, Title = "Nexum", Text = "Partenaire d'interopérabilité (CBT). Reçoit de Kuba la gamme tarifaire, la topologie (GTFS), les zones et les dates de débrayage pour reproduire le comportement attendu, et remonte ses propres validations. Expose aussi des API de distribution, gestion client et médias." },
        ["nexumint"] = new() { Cat = ArchCategory.Integration, Title = "NexumIntegration (AWS)", Detail = "nexum", Text = "Brique AWS côté Kuba (pas chez Nexum) qui fait le pont dans les deux sens : récupère les validations Nexum par webhook et les consolide pour UD Manager, et synchronise vers Nexum la gamme tarifaire, la topologie et les zones à partir du kubacache." },
        ["udmanager"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Detail = "udm", Text = "Point d'entrée central de toutes les UD (ventes, validations, contrôles), quelle que soit leur source. Dédoublonne, valide et consolide chaque UD avant de la distribuer vers les pipelines en aval." },
        ["pipeline"] = new() { Cat = ArchCategory.Pipeline, Title = "Prepare+ → Bulk → SIL → LGT", Text = "Pipeline historique de reconstruction de session : Prepare+ dépose les UD, Bulk les range par type, SIL reconstruit la session complète (T_SILR1 → T_SILR2 → T_SILA), et le résultat atterrit dans les tables LGT, visibles dans KubaPay." },
        ["analytic"] = new() { Cat = ArchCategory.Report, Title = "Analytic → Redshift → QuickSight", Text = "Extraction en flux continu (Kinesis Firehose) de chaque UD consolidée vers l'entrepôt de données Redshift, exploité ensuite dans les tableaux de bord QuickSight." },
        ["fraud"] = new() { Cat = ArchCategory.Fraud, Title = "Fraud", Text = "Notifié via SNS à chaque UD consolidée pertinente, pour la détection de fraude." },
        ["kubapay"] = new() { Cat = ArchCategory.KubaPay, Title = "KubaPay", Text = "Le back-office produit : Contract et Finance génèrent des commandes qui transitent par un WebHook interne vers Titan (ticketing), CCH (intégration comptable) et Compensation. Dialogue aussi avec Nexum pour la distribution, les clients et les médias." },

        ["udm_sources"] = new() { Cat = ArchCategory.Source, Title = "Sources", Text = "Terminaux, Nexum (côté NexumIntegration) et WS Vente appellent chacun leur propre API Gateway." },
        ["udm_apigw"] = new() { Cat = ArchCategory.Integration, Title = "API Gateway", Text = "DataIntegration-API (terminaux, WS Vente) et DataIntegrationPrivate-API (Nexum, eO) : un point d'entrée HTTP par type de source." },
        ["udm_lambda"] = new() { Cat = ArchCategory.Integration, Title = "Lambda fn-udmanager-api", Text = "Convertit la requête reçue en modèle interne et la dépose dans le datalake. En cas d'échec, l'erreur part dans un bucket dédié (api-input)." },
        ["udm_s3in"] = new() { Cat = ArchCategory.Integration, Title = "S3 datalake/In", Text = "Dépôt brut de toutes les UD, avant tout traitement." },
        ["udm_sqs"] = new() { Cat = ArchCategory.Integration, Title = "SQS sqs-udmanager-in", Text = "File d'attente qui déclenche la consolidation, avec jusqu'à plusieurs instances en parallèle." },
        ["udm_ecs"] = new() { Cat = ArchCategory.Hub, Title = "ECS ecs-udmanager", Text = "Service de consolidation : dédoublonnage (DynamoDB dbtable-UDManager-DuplicateToCatalog), validations technique puis fonctionnelle, consolidation du modèle en s'appuyant sur KubaCache (Redis) pour les données de référence." },
        ["udm_error"] = new() { Cat = ArchCategory.Fraud, Title = "S3 error (automatic / manual)", Text = "UD en échec. Un planificateur EventBridge relance automatiquement le traitement toutes les 6 heures via une Lambda de retry ; les erreurs « manual » attendent une intervention." },
        ["udm_archive"] = new() { Cat = ArchCategory.Report, Title = "S3 archive", Text = "UD consolidée avec succès, archivée par tenant / société / date." },

        ["ni_src"] = new() { Cat = ArchCategory.Nexum, Title = "Nexum (webhook)", Text = "Nexum déclenche un appel webhook vers Kuba dès qu'une nouvelle validation existe côté CBT." },
        ["ni_lfc"] = new() { Cat = ArchCategory.Integration, Title = "Lambda Valid.FileCreationApi", Text = "S'abonne à POST /nexum/api/v1/validations/filecreation-stream et dépose chaque validation reçue dans S3." },
        ["ni_s3in"] = new() { Cat = ArchCategory.Integration, Title = "S3 nexumintegration/In", Text = "Dépôt brut : nexumintegration/In/validation-nexum-[GUID].json" },
        ["ni_s2sproc"] = new() { Cat = ArchCategory.Integration, Title = "Lambda S3ToSQS-Processing", Text = "Déclenchée à chaque dépôt S3, envoie un message SQS avec l'URI du fichier (jusqu'à 10 instances en parallèle)." },
        ["ni_sqsproc"] = new() { Cat = ArchCategory.Integration, Title = "SQS sqs-processing", Text = "File d'attente de traitement." },
        ["ni_valproc"] = new() { Cat = ArchCategory.Integration, Title = "Lambda Validation.Processing", Text = "Vérifie les doublons (DynamoDB) et consolide la validation selon les règles métier Kuba (compteur de transaction, code session, code conducteur…)." },
        ["ni_ko"] = new() { Cat = ArchCategory.Fraud, Title = "S3 KO", Text = "Échec de consolidation (ex. hors période, aucun titre valable) → archivé, pas de suite automatique." },
        ["ni_relay"] = new() { Cat = ArchCategory.Integration, Title = "Relais S3 → SQS (sending)", Text = "Même mécanisme que côté réception, cette fois pour préparer l'envoi vers UD Manager." },
        ["ni_valsend"] = new() { Cat = ArchCategory.Integration, Title = "Lambda Valid.Sending", Text = "Envoie la validation consolidée à UD Manager. Succès → Out/OK, échec → Out/KO." },
        ["ni_udm"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Text = "La validation Nexum devient une UD comme une autre : dédoublonnée et consolidée avec le reste." }
    };

    public static readonly IReadOnlyDictionary<string, ArchJourney> Journeys = new Dictionary<string, ArchJourney>
    {
        ["terminal"] = new()
        {
            Title = "Terminaux → UD Manager → pipeline → KubaPay",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "terminaux" },
                new() { View = "general", NodeId = "udmanager", Via = "Ventes / validations / contrôles" },
                new() { View = "udm", NodeId = "udm_apigw", Via = "(entrée dans le détail AWS de UD Manager)" },
                new() { View = "udm", NodeId = "udm_lambda" },
                new() { View = "udm", NodeId = "udm_s3in" },
                new() { View = "udm", NodeId = "udm_sqs" },
                new() { View = "udm", NodeId = "udm_ecs", Via = "déclenche" },
                new() { View = "udm", NodeId = "udm_archive", Via = "OK" },
                new() { View = "general", NodeId = "pipeline", Via = "(retour vue générale) Extraction UD" },
                new() { View = "general", NodeId = "kubapay", Via = "Session complète → visible dans KubaPay" }
            }
        },
        ["nexum"] = new()
        {
            Title = "Nexum → NexumIntegration → UD Manager → KubaPay",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "nexum" },
                new() { View = "general", NodeId = "nexumint", Via = "Webhook validation" },
                new() { View = "nexum", NodeId = "ni_src", Via = "(entrée dans le détail AWS de NexumIntegration)" },
                new() { View = "nexum", NodeId = "ni_lfc" },
                new() { View = "nexum", NodeId = "ni_s3in" },
                new() { View = "nexum", NodeId = "ni_s2sproc" },
                new() { View = "nexum", NodeId = "ni_sqsproc" },
                new() { View = "nexum", NodeId = "ni_valproc" },
                new() { View = "nexum", NodeId = "ni_relay", Via = "OK" },
                new() { View = "nexum", NodeId = "ni_valsend" },
                new() { View = "nexum", NodeId = "ni_udm" },
                new() { View = "general", NodeId = "udmanager", Via = "(retour vue générale) devient une UD consolidée" },
                new() { View = "general", NodeId = "pipeline", Via = "Extraction UD" },
                new() { View = "general", NodeId = "kubapay", Via = "Session complète → visible dans KubaPay" }
            }
        },
        ["udmanager"] = new()
        {
            Title = "UD Manager → reporting",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "udmanager" },
                new() { View = "general", NodeId = "analytic", Via = "Extraction Analytic (Kinesis)" }
            }
        }
    };

    private static List<(double X, double Y)> Pts(params (double X, double Y)[] points) => points.ToList();
}
