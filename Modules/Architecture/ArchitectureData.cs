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
    KubaPay,
    Partner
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

    // Which node to land on inside Detail, when several general-view cards
    // share the same detail view but each belongs to a different part of
    // it (e.g. the Bulk/SIL/Logitran cards all open "sil", but each should
    // land on its own table). Falls back to DefaultSelection[Detail] when
    // null.
    public string? DetailSelect { get; init; }

    // When a card actually covers several distinct pieces of equipment that
    // each have their own architecture (e.g. "Terminaux" = DAT, TPV, eO...),
    // right-click offers one menu entry per option instead of the single
    // Detail/DetailSelect pair above, which can only point at one place.
    public IReadOnlyList<ArchDetailOption>? DetailOptions { get; init; }

    // When set, the node renders as an ERD-style database table (header +
    // one row per field, key fields bolded) instead of the plain
    // category-tag/label box used by every flow/pipeline diagram.
    public IReadOnlyList<ArchField>? Fields { get; init; }
}

// One entry in a node's or description's DetailOptions list -- see there.
public sealed class ArchDetailOption
{
    public required string Label { get; init; }
    public required string Detail { get; init; }
    public string? DetailSelect { get; init; }
}

// One row of an ERD-style entity node (ArchNode.Fields): a database table's
// own field name, bolded in the rendered box when it is that table's
// (primary) key.
public sealed class ArchField
{
    public required string Name { get; init; }
    public bool IsKey { get; init; }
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

    // The default placement anchors the label at the polyline's own
    // arc-length midpoint, which drifts along a fan-out's shared long
    // segment when sibling edges carry different amounts of path before
    // it (e.g. a bigger vertical detour) -- leaving labels that should
    // read as one aligned column instead landing at different X each.
    // Set this to pin the label at (LabelX, LabelY) itself instead.
    public bool PinLabel { get; init; }

    // Hex color (e.g. "#3B48CC") for a business-meaning color-coded edge,
    // such as which raw SILR1 table feeds which SILR2 one. Null uses the
    // default muted stroke.
    public string? Color { get; init; }

    // ERD cardinality markers (e.g. "1", "0..1", "1..N", "0..N"), rendered
    // as small text right next to each endpoint -- the textual equivalent
    // of a crow's-foot notation's tick/circle/fork, used by ERD-style
    // diagrams (entity nodes with Fields) only. From/To follow the same
    // ends as the edge's own From/To node ids.
    public string? FromCardinality { get; init; }
    public string? ToCardinality { get; init; }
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

    // See ArchNode.DetailSelect.
    public string? DetailSelect { get; init; }

    // See ArchNode.DetailOptions.
    public IReadOnlyList<ArchDetailOption>? DetailOptions { get; init; }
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

    // Groups the dropdown into "Brique" (by system/source) and "Composant"
    // (by UD type/element) entries.
    public required string Group { get; init; }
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
        [ArchCategory.Source] = "Source",
        [ArchCategory.Nexum] = "Nexum",
        [ArchCategory.Integration] = "Intégration AWS",
        [ArchCategory.Hub] = "Hub central",
        [ArchCategory.Pipeline] = "Pipeline legacy",
        [ArchCategory.Report] = "Reporting",
        [ArchCategory.Fraud] = "Fraude / erreur",
        [ArchCategory.KubaPay] = "KubaPay",
        [ArchCategory.Partner] = "Partenaire externe"
    };

    public static readonly IReadOnlyDictionary<string, string> DefaultSelection = new Dictionary<string, string>
    {
        ["general"] = "udmanager",
        ["cityway"] = "cw_export",
        ["api_sales_internal"] = "as_panier",
        ["vpc_cycle"] = "vpc_tpv",
        ["udm"] = "udm_ecs",
        ["udm_ecs_internal"] = "ecsi_valtech",
        ["nexum"] = "ni_valproc",
        ["sil"] = "sil2_session",
        ["kubapay"] = "kp_webhook",
        ["kubapay_export"] = "kpe_generation",
        ["openpayment_emv"] = "op_micropayments",
        ["sdh_sales_osdm"] = "sdho_booking",
        ["sdh_sales_v3"] = "sdhv3_booking",
        ["sdh_booking_lifecycle"] = "sdhl_prebooked",
        ["sdh_refund_flow"] = "sdhr_propose",
        ["fine_settlement"] = "fs_fraudapi",
        ["titan_files"] = "tf_kuba",
        ["sepa_direct_debit"] = "sdd_directdebit",
        ["mticket_purchase"] = "mt_app",
        ["analytic"] = "an_glue",
        ["cch"] = "cch_aurora",
        ["wsvente"] = "wv_wsvente",
        ["gds"] = "gds_ws",
        ["wscustomer"] = "wsc_ws",
        ["wsmedia"] = "wsm_ws",
        ["wsauth"] = "wsa_ga",
        ["wspublicapi"] = "wpa_api",
        ["wsqrv"] = "wq_qrv",
        ["prepare"] = "pp_prepare",
        ["pdc"] = "pdc_device",
        ["eo"] = "eo_embarque",
        ["eo_internal"] = "eoi_queuein",
        ["dat"] = "dat_front",
        ["dat_distribution"] = "dd_card"
    };

    // "Terminaux" covers several kinds of equipment that don't share one
    // architecture -- shared between the node (right-click menu) and its
    // Descriptions entry (panel buttons) so both offer the same choices.
    private static readonly IReadOnlyList<ArchDetailOption> TerminauxDetailOptions = new List<ArchDetailOption>
    {
        new() { Label = "DAT", Detail = "dat" },
        new() { Label = "TPV", Detail = "wsvente", DetailSelect = "wv_tpv" },
        new() { Label = "EMV", Detail = "eo" },
        new() { Label = "PDC", Detail = "pdc" }
    };

    // The legacy on-premise webservices (WS Vente, GDS, WS Customer, WS
    // Media...) are a family of their own, colocalised in IIS on the COM /
    // APP servers -- grouped here under one node rather than piled onto
    // Terminaux, which is about the equipment that calls them, not the
    // servers themselves. Shared between the node (right-click menu) and
    // its Descriptions entry (panel buttons) so both offer the same choices.
    private static readonly IReadOnlyList<ArchDetailOption> WebServiceDetailOptions = new List<ArchDetailOption>
    {
        new() { Label = "WS Vente", Detail = "wsvente" },
        new() { Label = "GDS", Detail = "gds" },
        new() { Label = "Customer", Detail = "wscustomer" },
        new() { Label = "Media", Detail = "wsmedia" },
        new() { Label = "Authentification", Detail = "wsauth" },
        new() { Label = "PublicAPI", Detail = "wspublicapi" },
        new() { Label = "QRV", Detail = "wsqrv" }
    };

    // SDH (Sales Distribution Hub) : plateforme OSDM dédiée au ferré,
    // plusieurs facettes distinctes sourcées d'un Stoplight dédié (doc
    // "Introduction to SDH" + schémas de flux/cycle de vie partagés par
    // l'utilisateur) -- chacune a sa propre vue, pas de point d'entrée
    // unique. Shared between the node (right-click menu) and its
    // Descriptions entry (panel buttons) so both offer the same choices.
    private static readonly IReadOnlyList<ArchDetailOption> SdhDetailOptions = new List<ArchDetailOption>
    {
        new() { Label = "Flux de vente OSDM (générique)", Detail = "sdh_sales_osdm" },
        new() { Label = "Cycle de vente V3 (actuel)", Detail = "sdh_sales_v3" },
        new() { Label = "Cycle de vie d'un booking part", Detail = "sdh_booking_lifecycle" },
        new() { Label = "Flux après-vente (remboursement)", Detail = "sdh_refund_flow" }
    };

    // Le domaine Financial traite deux dossiers distincts (S3
    // financialdomain) avec une chaîne AWS identique mais indépendante
    // chacun -- confirmé par deux state machines Step Functions séparées
    // fournies par l'utilisateur (Order et Validation).
    private static readonly IReadOnlyList<ArchDetailOption> FinancialDetailOptions = new List<ArchDetailOption>
    {
        new() { Label = "Order", Detail = "financial_order", DetailSelect = "fo_s3" },
        new() { Label = "Validation", Detail = "financial_validation", DetailSelect = "fv_s3" }
    };

    public static readonly IReadOnlyList<ArchJourneyOption> JourneyOptions = new List<ArchJourneyOption>
    {
        new() { Key = "validation", Label = "UD Validation", Group = "Composant" },
        new() { Key = "order", Label = "UD Vente", Group = "Composant" },
        new() { Key = "stop", Label = "UD Stop", Group = "Composant" },
        new() { Key = "service", Label = "UD Service", Group = "Composant" },
        new() { Key = "inspection", Label = "UD Control", Group = "Composant" },
        new() { Key = "fichiersdd", Label = "Fichier SDD", Group = "Composant" },
        new() { Key = "fichierbulk", Label = "Fichier Bulk", Group = "Composant" },
        new() { Key = "statprepare", Label = "Stat Prepare", Group = "Composant" },
        new() { Key = "pvfraud", Label = "PV Fraud", Group = "Composant" },
        new() { Key = "statscch", Label = "Stats CCH", Group = "Composant" },
        new() { Key = "statfinance", Label = "Stat Finance", Group = "Composant" },
        new() { Key = "tapemv", Label = "Tap EMV", Group = "Composant" },
        new() { Key = "brique_prepare", Label = "Prepare", Group = "Brique" },
        new() { Key = "brique_sdd", Label = "SDD", Group = "Brique" },
        new() { Key = "brique_bulk", Label = "Bulk", Group = "Brique" },
        new() { Key = "brique_sil", Label = "SIL", Group = "Brique" },
        new() { Key = "udmanager", Label = "UDM", Group = "Brique" },
        new() { Key = "brique_kp", Label = "KP", Group = "Brique" },
        new() { Key = "nexum", Label = "Nexum", Group = "Brique" },
        new() { Key = "brique_eo", Label = "eO", Group = "Brique" }
    };

    private static ArchDiagram BuildGeneral() => new()
    {
        Key = "general",
        Title = "Vue générale",
        W = 1900,
        H = 600,
        Nodes = new List<ArchNode>
        {
            new() { Id = "terminaux", X = 20, Y = 20, W = 200, H = 90, Cat = ArchCategory.Source, Label = "Terminaux\nPAX, EMB, TPV, EMV", DetailOptions = TerminauxDetailOptions },
            new() { Id = "api_sales", X = 380, Y = 20, W = 180, H = 90, Cat = ArchCategory.Integration, Label = "API Sales\n(panier, vente)", Detail = "api_sales_internal" },
            new() { Id = "wsvente", X = 20, Y = 130, W = 200, H = 90, Cat = ArchCategory.Source, Label = "WebServices (legacy)\nVente, GDS, Customer...", DetailOptions = WebServiceDetailOptions },
            new() { Id = "nexum", X = 20, Y = 240, W = 200, H = 90, Cat = ArchCategory.Nexum, Label = "Nexum" },
            new() { Id = "nexumint", X = 340, Y = 230, W = 180, H = 110, Cat = ArchCategory.Integration, Label = "NexumIntegration\n(AWS)", Detail = "nexum" },
            new() { Id = "udmanager", X = 600, Y = 150, W = 190, H = 250, Cat = ArchCategory.Hub, Label = "UD Manager", Detail = "udm" },
            new() { Id = "pipeline_bulk", X = 990, Y = 150, W = 150, H = 80, Cat = ArchCategory.Pipeline, Label = "Bulk", Detail = "sil", DetailSelect = "sil_bulk" },
            new() { Id = "pipeline_sil", X = 1190, Y = 150, W = 150, H = 80, Cat = ArchCategory.Pipeline, Label = "SIL", Detail = "sil", DetailSelect = "sil2_session" },
            new() { Id = "pipeline_lgt", X = 1390, Y = 150, W = 150, H = 80, Cat = ArchCategory.Pipeline, Label = "Logitran (LGT)", Detail = "sil", DetailSelect = "lgt_session" },
            new() { Id = "analytic", X = 990, Y = 235, W = 260, H = 80, Cat = ArchCategory.Report, Label = "Analytic → Redshift\n→ QuickSight", Detail = "analytic", DetailSelect = "an_glue" },
            new() { Id = "fraud", X = 990, Y = 320, W = 260, H = 80, Cat = ArchCategory.Fraud, Label = "Fraud", Detail = "pdc", DetailSelect = "pdc_fraud" },
            new() { Id = "kubapay", X = 330, Y = 460, W = 420, H = 110, Cat = ArchCategory.KubaPay, Label = "KubaPay\nContract · Finance · WebHook · Titan · CCH · Compensation", Detail = "kubapay", DetailSelect = "kp_webhook" },
            new() { Id = "cityway_integration", X = 1560, Y = 240, W = 260, H = 110, Cat = ArchCategory.Integration, Label = "KP Cityway Integration", Detail = "cityway" },
            new() { Id = "cityway", X = 1570, Y = 400, W = 240, H = 90, Cat = ArchCategory.Partner, Label = "Cityway" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "terminaux", To = "api_sales", Points = Pts((220,65),(380,65)), Label = "Ventes / validations / contrôles", LabelX = 300, LabelY = 55 },
            new() { From = "api_sales", To = "udmanager", Points = Pts((470,110),(470,160),(600,160)) },
            new() { From = "wsvente", To = "udmanager", Points = Pts((220,175),(568,175),(568,330),(600,330)), Label = "Flux legacy (JSON/XML)", LabelX = 394, LabelY = 165 },
            new() { From = "nexum", To = "nexumint", Points = Pts((220,270),(340,270)), Label = "Webhook", LabelX = 280, LabelY = 205 },
            new() { From = "nexumint", To = "nexum", Points = Pts((340,300),(220,300)), Label = "Topologie / tarifs / zones / débrayage", LabelX = 280, LabelY = 365 },
            new() { From = "nexumint", To = "udmanager", Points = Pts((520,285),(560,285),(560,275),(600,275)), Label = "Validation", LabelX = 558, LabelY = 220 },
            new() { From = "udmanager", To = "pipeline_bulk", Points = Pts((790,190),(990,190)), Label = "Extraction UD (legacy)", LabelX = 890, LabelY = 180 },
            new() { From = "pipeline_bulk", To = "pipeline_sil", Points = Pts((1140,190),(1190,190)) },
            new() { From = "pipeline_sil", To = "pipeline_lgt", Points = Pts((1340,190),(1390,190)) },
            new() { From = "udmanager", To = "analytic", Points = Pts((790,275),(990,275)), Label = "Extraction Analytic (majoritaire)", LabelX = 890, LabelY = 265 },
            new() { From = "udmanager", To = "fraud", Points = Pts((790,360),(990,360)), Label = "SNS", LabelX = 890, LabelY = 350 },
            new() { From = "nexum", To = "kubapay", Points = Pts((120,330),(120,445),(480,445),(480,460)), Label = "Distribution / Customer / Media (API)", LabelX = 300, LabelY = 435 },
            new() { From = "pipeline_lgt", To = "kubapay", Points = Pts((1465,230),(1465,520),(750,520)), Dashed = true, Label = "→ KubaPay", LabelX = 1465, LabelY = 378 },
            new() { From = "analytic", To = "cityway_integration", Points = Pts((1250,275),(1400,275),(1400,295),(1560,295)), Dashed = true, Label = "export périodique de données analytiques (Data analytics database) -- voir le détail", LabelX = 1400, LabelY = 220, PinLabel = true },
            new() { From = "cityway_integration", To = "cityway", Points = Pts((1690,350),(1690,400)) }
        }
    };

    // KP Cityway Integration: periodic export of reporting data (JSON,
    // zipped) for the Cityway partner to pull, sourced from two documents
    // the user shared: a Stoplight "Flows" sequence diagram (application-
    // level: auth, AWS CLI sync, ack) and a separate AWS architecture
    // diagram (infrastructure-level: named Lambdas/API Gateway/S3/Glacier,
    // and a confirmed "Data analytics database" source on Kubapay's own AWS
    // account). The two agree on the overall shape; cw_auth (the auth
    // handshake) only appears in the sequence diagram -- kept as confirmed
    // by that source, even though the architecture diagram, being
    // infrastructure-focused, doesn't depict it separately.
    private static ArchDiagram BuildCityway() => new()
    {
        Key = "cityway",
        Title = "KP Cityway Integration — export quotidien",
        W = 1260,
        H = 650,
        Nodes = new List<ArchNode>
        {
            new() { Id = "cw_trigger", X = 460, Y = 40, W = 200, H = 90, Cat = ArchCategory.Integration, Label = "Déclencheur périodique" },
            new() { Id = "cw_source", X = 20, Y = 200, W = 220, H = 100, Cat = ArchCategory.Source, Label = "Data analytics database\n(compte AWS Kubapay)" },
            new() { Id = "cw_export", X = 460, Y = 200, W = 200, H = 100, Cat = ArchCategory.Pipeline, Label = "AWS Export Lambda" },
            new() { Id = "cw_mains3", X = 700, Y = 200, W = 200, H = 100, Cat = ArchCategory.Integration, Label = "AWS S3\n(principal)" },
            new() { Id = "cw_sync", X = 1000, Y = 200, W = 220, H = 100, Cat = ArchCategory.Partner, Label = "Cityway\n(Kubapay Reporting client)" },
            new() { Id = "cw_auth", X = 1000, Y = 360, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "Authentification\n(KubaPay_API)" },
            new() { Id = "cw_gateway", X = 700, Y = 360, W = 200, H = 90, Cat = ArchCategory.Integration, Label = "Amazon API Gateway" },
            new() { Id = "cw_ack", X = 460, Y = 360, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "AWS Acquit Lambda" },
            new() { Id = "cw_temps3", X = 460, Y = 520, W = 200, H = 90, Cat = ArchCategory.Integration, Label = "AWS S3 Temp repository" },
            new() { Id = "cw_glacier", X = 700, Y = 520, W = 200, H = 90, Cat = ArchCategory.Report, Label = "Amazon S3 Glacier" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "cw_trigger", To = "cw_export", Points = Pts((560,130),(560,200)), Label = "Periodical launch", LabelX = 575, LabelY = 165, PinLabel = true },
            new() { From = "cw_source", To = "cw_export", Points = Pts((240,250),(460,250)), Label = "Get Data from Kubapay", LabelX = 350, LabelY = 240 },
            new() { From = "cw_export", To = "cw_mains3", Points = Pts((660,250),(700,250)), Label = "Push zip files", LabelX = 680, LabelY = 240 },
            new() { From = "cw_sync", To = "cw_mains3", Points = Pts((1000,250),(900,250)), Label = "Get file from S3 repository", LabelX = 950, LabelY = 240 },
            new() { From = "cw_sync", To = "cw_auth", Points = Pts((1030,300),(1030,360)), Label = "Auth request", LabelX = 1000, LabelY = 330, PinLabel = true },
            new() { From = "cw_auth", To = "cw_sync", Points = Pts((1170,360),(1170,300)), Label = "Auth response", LabelX = 1200, LabelY = 330, PinLabel = true },
            new() { From = "cw_sync", To = "cw_gateway", Points = Pts((1000,280),(950,280),(950,405),(900,405)), Label = "Acquit file", LabelX = 950, LabelY = 265, PinLabel = true },
            new() { From = "cw_gateway", To = "cw_ack", Points = Pts((700,405),(660,405)) },
            new() { From = "cw_mains3", To = "cw_temps3", Points = Pts((800,300),(800,330),(560,330),(560,520)), Label = "Move file from S3 (via AWS Acquit Lambda, après ack)", LabelX = 680, LabelY = 315, PinLabel = true },
            new() { From = "cw_temps3", To = "cw_glacier", Points = Pts((660,565),(700,565)), Label = "Archive files", LabelX = 680, LabelY = 550 }
        }
    };

    // Internal breakdown of api_sales (API Sales), itself unchanged. The main
    // sequence (panier → produits → checkout → paiement → commande) is
    // sourced from a Sale API sequence diagram the user shared (Stoplight
    // technical doc), which confirms and refines the original text-only
    // description : POST Carts, GET Products + POST Carts/Items (en boucle),
    // POST Cart/Checkouts (calcule le montant), POST Checkouts/Payments,
    // POST Checkouts/Orders (crée le contrat). Après-vente (remboursement,
    // libération, annulation, échange) reste sourcé du texte Confluence
    // d'origine, inchangé depuis le premier éclatement de ce nœud.
    private static ArchDiagram BuildApiSalesInternal() => new()
    {
        Key = "api_sales_internal",
        Title = "API Sales — panier, commande et après-vente",
        W = 1200,
        H = 500,
        Nodes = new List<ArchNode>
        {
            new() { Id = "as_panier", X = 20, Y = 150, W = 190, H = 100, Cat = ArchCategory.Pipeline, Label = "Création du panier\n(POST Carts)" },
            new() { Id = "as_produits", X = 240, Y = 150, W = 190, H = 100, Cat = ArchCategory.Pipeline, Label = "Ajout des produits\n(GET Products, POST Carts/Items)" },
            new() { Id = "as_checkout", X = 460, Y = 150, W = 190, H = 100, Cat = ArchCategory.Pipeline, Label = "Checkout\n(POST Cart/Checkouts)" },
            new() { Id = "as_paiement", X = 680, Y = 150, W = 170, H = 100, Cat = ArchCategory.Pipeline, Label = "Paiement\n(POST Checkouts/Payments)", DetailOptions = new List<ArchDetailOption> { new() { Label = "Produit PostPaiement", Detail = "sepa_direct_debit" } } },
            new() { Id = "as_commande", X = 880, Y = 140, W = 230, H = 120, Cat = ArchCategory.Hub, Label = "Commande\n(POST Checkouts/Orders -- crée le contrat)", Detail = "kubapay", DetailSelect = "kp_contract" },
            new() { Id = "as_remboursement", X = 40, Y = 350, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Remboursement\n(partiel/total)" },
            new() { Id = "as_liberation", X = 300, Y = 350, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Libération\n(rétractation)" },
            new() { Id = "as_annulation", X = 560, Y = 350, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Annulation\n(titres émis)" },
            new() { Id = "as_echange", X = 820, Y = 350, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Échange\n(autre produit)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "as_panier", To = "as_produits", Points = Pts((210,200),(240,200)), Label = "contexte partagé (id panier)", LabelX = 225, LabelY = 110, PinLabel = true },
            new() { From = "as_produits", To = "as_checkout", Points = Pts((430,200),(460,200)) },
            new() { From = "as_checkout", To = "as_paiement", Points = Pts((650,200),(680,200)), Label = "Checkout (id + montant à payer)", LabelX = 665, LabelY = 110, PinLabel = true },
            new() { From = "as_paiement", To = "as_commande", Points = Pts((850,200),(880,200)) },
            new() { From = "as_commande", To = "as_remboursement", Points = Pts((995,260),(995,300),(150,300),(150,350)), Dashed = true, Label = "remboursement", LabelX = 150, LabelY = 320, PinLabel = true },
            new() { From = "as_commande", To = "as_liberation", Points = Pts((995,260),(995,300),(410,300),(410,350)), Dashed = true, Label = "libération", LabelX = 410, LabelY = 320, PinLabel = true },
            new() { From = "as_commande", To = "as_annulation", Points = Pts((995,260),(995,300),(670,300),(670,350)), Dashed = true, Label = "annulation", LabelX = 670, LabelY = 320, PinLabel = true },
            new() { From = "as_commande", To = "as_echange", Points = Pts((995,260),(995,300),(930,300),(930,350)), Dashed = true, Label = "échange", LabelX = 930, LabelY = 320, PinLabel = true }
        }
    };

    // VPC (Vente Par Correspondance) cycle: scattered across wv_tpv, wv_sdd
    // and wv_prepare's own text with no unifying diagram -- pure visual
    // reorganization of already-confirmed facts, no new research. Hooked
    // under wv_tpv (the node whose text already mentions "peut aussi
    // initier une VPC"). Cross-links back to the existing Prepare+ and
    // KubaPay/SBI details rather than duplicating them.
    private static ArchDiagram BuildVpcCycle() => new()
    {
        Key = "vpc_cycle",
        Title = "Cycle de la VPC (vente par correspondance)",
        W = 1820,
        H = 380,
        Nodes = new List<ArchNode>
        {
            new() { Id = "vpc_tpv", X = 20, Y = 150, W = 200, H = 100, Cat = ArchCategory.Source, Label = "TPV" },
            new() { Id = "vpc_exec", X = 260, Y = 150, W = 220, H = 100, Cat = ArchCategory.Pipeline, Label = "Exécution de la VPC\n(embarqués ou TPV)" },
            new() { Id = "vpc_sdd", X = 520, Y = 150, W = 220, H = 100, Cat = ArchCategory.Pipeline, Label = "SDD" },
            new() { Id = "vpc_prepare", X = 780, Y = 150, W = 220, H = 100, Cat = ArchCategory.Hub, Label = "Prepare+\n(extraction des stats)", Detail = "prepare", DetailSelect = "pp_prepare" },
            new() { Id = "vpc_csv", X = 1040, Y = 150, W = 200, H = 100, Cat = ArchCategory.Pipeline, Label = "CSV\n(statut par VPC)" },
            new() { Id = "vpc_tri", X = 1280, Y = 150, W = 220, H = 100, Cat = ArchCategory.Pipeline, Label = "Tri par statut\n(traité / erreur)" },
            new() { Id = "vpc_update", X = 1540, Y = 140, W = 240, H = 120, Cat = ArchCategory.Hub, Label = "Mise à jour du statut VPC\n(SDD / SBI)", Detail = "kubapay", DetailSelect = "kp_sbi" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "vpc_tpv", To = "vpc_exec", Points = Pts((220,200),(260,200)), Label = "initie une VPC (rechargement à distance, sans carte)", LabelX = 240, LabelY = 110, PinLabel = true },
            new() { From = "vpc_exec", To = "vpc_sdd", Points = Pts((480,200),(520,200)), Label = "accusé de réception VPC", LabelX = 500, LabelY = 110, PinLabel = true },
            new() { From = "vpc_sdd", To = "vpc_tpv", Points = Pts((630,250),(630,320),(120,320),(120,250)), Dashed = true, Label = "envoi quotidien des VPC en attente", LabelX = 375, LabelY = 335, PinLabel = true },
            new() { From = "vpc_sdd", To = "vpc_prepare", Points = Pts((740,200),(780,200)), Label = "comptes-rendus VPC (même chemin que carte/liste noire)", LabelX = 760, LabelY = 110, PinLabel = true },
            new() { From = "vpc_prepare", To = "vpc_csv", Points = Pts((1000,200),(1040,200)), Label = "extraction stats", LabelX = 1020, LabelY = 110, PinLabel = true },
            new() { From = "vpc_csv", To = "vpc_tri", Points = Pts((1240,200),(1280,200)) },
            new() { From = "vpc_tri", To = "vpc_update", Points = Pts((1500,200),(1540,200)), Label = "statut (traité / erreur)", LabelX = 1520, LabelY = 110, PinLabel = true }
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
            new() { Id = "udm_ecs", X = 1080, Y = 110, W = 280, H = 180, Cat = ArchCategory.Hub, Label = "ECS ecs-udmanager\nValidations → Dédoublonnage (DynamoDB) → Consolidation (+ KubaCache)", Detail = "udm_ecs_internal" },
            new() { Id = "udm_error", X = 1080, Y = 10, W = 280, H = 80, Cat = ArchCategory.Fraud, Label = "S3 datalake/error/{automatic|manual}" },
            new() { Id = "udm_archive", X = 1080, Y = 320, W = 280, H = 80, Cat = ArchCategory.Report, Label = "S3 datalake/archive/{Tenant}/{Company}/{Date}" },
            new() { Id = "udm_lambda_s3tosqs", X = 680, Y = 300, W = 200, H = 90, Cat = ArchCategory.Integration, Label = "Lambda\nfn-udmanager-s3tosqs" },
            new() { Id = "udm_archive_in", X = 900, Y = 300, W = 150, H = 90, Cat = ArchCategory.Report, Label = "S3\ndatalake/archive/In" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "udm_sources", To = "udm_apigw", Points = Pts((180,200),(230,200)) },
            new() { From = "udm_apigw", To = "udm_lambda", Points = Pts((410,200),(460,200)) },
            new() { From = "udm_lambda", To = "udm_s3in", Points = Pts((630,200),(680,200)) },
            new() { From = "udm_s3in", To = "udm_sqs", Points = Pts((830,200),(880,200)) },
            new() { From = "udm_sqs", To = "udm_ecs", Points = Pts((1030,200),(1080,200)) },
            new() { From = "udm_ecs", To = "udm_error", Points = Pts((1220,110),(1220,90)), Label = "KO", LabelX = 1235, LabelY = 98 },
            new() { From = "udm_ecs", To = "udm_archive", Points = Pts((1220,290),(1220,320)), Label = "OK", LabelX = 1235, LabelY = 303 },
            new() { From = "udm_error", To = "udm_sqs", Points = Pts((1360,50),(1390,50),(1390,130),(955,130),(955,150)), Dashed = true },
            new() { From = "udm_s3in", To = "udm_lambda_s3tosqs", Points = Pts((730,250),(730,275),(780,275),(780,300)) },
            new() { From = "udm_lambda_s3tosqs", To = "udm_sqs", Points = Pts((780,300),(780,260),(955,260),(955,250)), Label = "relecture (replay)", LabelX = 867, LabelY = 275, PinLabel = true },
            new() { From = "udm_lambda_s3tosqs", To = "udm_archive_in", Points = Pts((880,345),(900,345)) }
        }
    };

    // Internal breakdown of udm_ecs (ECS ecs-udmanager), itself unchanged.
    // Sourced from the same confirmed facts as the single-box description it
    // replaces (schéma de référence du cycle de vie d'une UD + state machine):
    // validation technique/fonctionnelle, dédoublonnage (DynamoDB
    // dbtable-UDManager-DuplicateToCatalog), consolidation (KubaCache +
    // base KubaPay), puis les 4 passes du modèle de vente. Pas de nouvelle
    // recherche Confluence -- simple éclatement visuel d'un texte déjà
    // confirmé. La réserve sur la DLQ/l'outil de correction ("vu sur un
    // projet, à confirmer ailleurs") reste portée telle quelle.
    // CORRIGÉ : une 5e passe "ItemInconsistency" figurait ici, sourcée d'une
    // recherche Confluence antérieure à cette fenêtre de travail. Une page
    // officielle d'architecture ("BKO - MDW - UD Manager - Cycle de vie des
    // UD") liste la chaîne réelle de ConsolidationProcess et n'en confirme
    // que 4 : ConsolideAgent, ConsolideOperationCodeType, ConsolideBalance,
    // ConsolideTicketingInformations -- "ItemInconsistency" retirée en
    // conséquence.
    private static ArchDiagram BuildUdmEcsInternal() => new()
    {
        Key = "udm_ecs_internal",
        Title = "UD Manager — consolidation (ECS)",
        W = 1900,
        H = 580,
        Nodes = new List<ArchNode>
        {
            new() { Id = "ecsi_valtech", X = 20, Y = 150, W = 190, H = 100, Cat = ArchCategory.Pipeline, Label = "Validation technique" },
            new() { Id = "ecsi_valfonc", X = 240, Y = 150, W = 190, H = 100, Cat = ArchCategory.Pipeline, Label = "Validation fonctionnelle" },
            new() { Id = "ecsi_dedup", X = 460, Y = 150, W = 240, H = 100, Cat = ArchCategory.Pipeline, Label = "Dédoublonnage\n(technique, fonctionnel, hash)" },
            new() { Id = "ecsi_dlq", X = 460, Y = 320, W = 240, H = 90, Cat = ArchCategory.Fraud, Label = "DLQ\n(doublon détecté)" },
            new() { Id = "ecsi_dlqtool", X = 460, Y = 450, W = 240, H = 90, Cat = ArchCategory.Fraud, Label = "Outil de correction /\nréinjection manuelle" },
            new() { Id = "ecsi_consolidation", X = 730, Y = 150, W = 260, H = 100, Cat = ArchCategory.Hub, Label = "Consolidation du modèle\n(KubaCache + base KubaPay)" },
            new() { Id = "ecsi_agent", X = 1020, Y = 150, W = 160, H = 100, Cat = ArchCategory.Pipeline, Label = "1. Agent" },
            new() { Id = "ecsi_opcode", X = 1210, Y = 150, W = 200, H = 100, Cat = ArchCategory.Pipeline, Label = "2. OperationCodeType" },
            new() { Id = "ecsi_balance", X = 1440, Y = 150, W = 170, H = 100, Cat = ArchCategory.Pipeline, Label = "3. Balance" },
            new() { Id = "ecsi_ticketing", X = 1640, Y = 150, W = 210, H = 100, Cat = ArchCategory.Pipeline, Label = "4. TicketingInformation" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "ecsi_valtech", To = "ecsi_valfonc", Points = Pts((210,200),(240,200)) },
            new() { From = "ecsi_valfonc", To = "ecsi_dedup", Points = Pts((430,200),(460,200)) },
            new() { From = "ecsi_dedup", To = "ecsi_consolidation", Points = Pts((700,200),(730,200)), Label = "OK (pas de doublon)", LabelX = 715, LabelY = 110 },
            new() { From = "ecsi_dedup", To = "ecsi_dlq", Points = Pts((580,250),(580,320)), Label = "doublon détecté", LabelX = 740, LabelY = 285, PinLabel = true },
            new() { From = "ecsi_dlq", To = "ecsi_dlqtool", Points = Pts((580,410),(580,450)) },
            new() { From = "ecsi_consolidation", To = "ecsi_agent", Points = Pts((990,200),(1020,200)), Label = "modèle de vente : 4 passes successives, dans l'ordre", LabelX = 1310, LabelY = 90, PinLabel = true },
            new() { From = "ecsi_agent", To = "ecsi_opcode", Points = Pts((1180,200),(1210,200)) },
            new() { From = "ecsi_opcode", To = "ecsi_balance", Points = Pts((1410,200),(1440,200)) },
            new() { From = "ecsi_balance", To = "ecsi_ticketing", Points = Pts((1610,200),(1640,200)) }
        }
    };

    private static ArchDiagram BuildNexum() => new()
    {
        Key = "nexum",
        Title = "NexumIntegration — détail AWS",
        W = 1870,
        H = 680,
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
            new() { Id = "ni_udm", X = 1650, Y = 110, W = 200, H = 100, Cat = ArchCategory.Hub, Label = "UD Manager" },

            new() { Id = "ni_topo_import", X = 20, Y = 230, W = 180, H = 90, Cat = ArchCategory.Integration, Label = "Import topologie\n(HASTUS → BRIO)" },
            new() { Id = "ni_param_push", X = 230, Y = 230, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "Envoi de Paramétrage\n(manuel, ou auto 3h en prod)" },
            new() { Id = "ni_push_kubacache", X = 20, Y = 340, W = 180, H = 90, Cat = ArchCategory.Integration, Label = "Kubacache\n(régénération)" },
            new() { Id = "ni_push_gtfsexport", X = 240, Y = 340, W = 200, H = 90, Cat = ArchCategory.Integration, Label = "StepFunction\nGtfsExport-Generator" },
            new() { Id = "ni_push_generator", X = 480, Y = 340, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "StepFunction\nNexumIntegration-Generator" },
            new() { Id = "ni_push_gtfssync", X = 1050, Y = 320, W = 220, H = 70, Cat = ArchCategory.Integration, Label = "Lambda\nGtfsSync-NexumIntegration" },
            new() { Id = "ni_push_areasync", X = 1050, Y = 400, W = 220, H = 70, Cat = ArchCategory.Integration, Label = "Lambda\nAreaSync-NexumIntegration" },
            new() { Id = "ni_push_faresync", X = 1050, Y = 480, W = 220, H = 70, Cat = ArchCategory.Integration, Label = "Lambda\nFareSettingsUpdate-NexumIntegration" },
            new() { Id = "ni_push_disengagesync", X = 1050, Y = 560, W = 220, H = 70, Cat = ArchCategory.Integration, Label = "Lambda\nDisengagementSync-NexumIntegration" },
            new() { Id = "ni_push_nexum", X = 1330, Y = 400, W = 180, H = 150, Cat = ArchCategory.Nexum, Label = "Nexum" }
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
            new() { From = "ni_valsend", To = "ni_udm", Points = Pts((1630,160),(1650,160)) },

            new() { From = "ni_topo_import", To = "ni_push_kubacache", Points = Pts((110,320),(110,340)) },
            new() { From = "ni_param_push", To = "ni_push_kubacache", Points = Pts((340,320),(340,385),(200,385)), Label = "régénère tout le cache", LabelX = 270, LabelY = 350, PinLabel = true },
            new() { From = "ni_push_kubacache", To = "ni_push_gtfsexport", Points = Pts((200,385),(240,385)), Label = "EventBridge (LaunchGtfsExportEventType)", LabelX = 220, LabelY = 450, PinLabel = true },
            new() { From = "ni_push_gtfsexport", To = "ni_push_generator", Points = Pts((440,385),(480,385)), Label = "EventBridge (LaunchNexumSynchronizationEventType)", LabelX = 460, LabelY = 300, PinLabel = true },
            new() { From = "ni_push_generator", To = "ni_push_gtfssync", Points = Pts((700,350),(760,350),(760,355),(1050,355)), Label = "topologie", LabelX = 905, LabelY = 355, PinLabel = true },
            new() { From = "ni_push_generator", To = "ni_push_areasync", Points = Pts((700,370),(760,370),(760,435),(1050,435)), Label = "zones", LabelX = 905, LabelY = 435, PinLabel = true },
            new() { From = "ni_push_generator", To = "ni_push_faresync", Points = Pts((700,390),(760,390),(760,515),(1050,515)), Label = "gamme tarifaire", LabelX = 905, LabelY = 515, PinLabel = true },
            new() { From = "ni_push_generator", To = "ni_push_disengagesync", Points = Pts((700,415),(760,415),(760,595),(1050,595)), Label = "débrayage", LabelX = 905, LabelY = 595, PinLabel = true },
            new() { From = "ni_push_gtfssync", To = "ni_push_nexum", Points = Pts((1270,355),(1295,355),(1295,420),(1330,420)) },
            new() { From = "ni_push_areasync", To = "ni_push_nexum", Points = Pts((1270,435),(1295,435),(1295,450),(1330,450)) },
            new() { From = "ni_push_faresync", To = "ni_push_nexum", Points = Pts((1270,515),(1295,515),(1295,480),(1330,480)) },
            new() { From = "ni_push_disengagesync", To = "ni_push_nexum", Points = Pts((1270,595),(1295,595),(1295,510),(1330,510)) }
        }
    };

    // The SIL/Bulk reconstruction pipeline's own table-level mapping:
    // T_SILR1 (raw, one table per UD category) -> T_SILR2 (buffer tables,
    // several raw categories merged per target) -> T_SILA (validated,
    // ready for LGT) -> T_(LGT) (final, visible in KubaPay). The colored
    // SILR1->SILR2 edges are the real business logic (which raw category
    // feeds which reconstructed table); SILR2->SILA and SILA->LGT are a
    // plain one-to-one continuation, so left uncolored.
    private static ArchDiagram BuildSil()
    {
        const double bulkRight = 220, col1Left = 260, col1Right = 460, col2Left = 640, col2Right = 840, col3Left = 1020, col3Right = 1220, col4Left = 1400;
        const double laneBulk = 240, lane12 = 550, lane23 = 930, lane34 = 1310;

        const double cBulk = 372;
        const double c1Service = 48, c1Stop = 156, c1Validation = 264, c1Inspection = 372, c1Order = 480, c1OrderItem = 588, c1OrderPayment = 696;

        const double c2Session = 45, c2Mission = 115, c2Arret = 185, c2Transaction = 255, c2Localisation = 325, c2Controle = 395, c2Facture = 465, c2LigneFacture = 535, c2DetailMontant = 605, c2LocalisationVas = 675;

        const double c34Session = 45, c34Mission = 115, c34Arret = 185, c34Transaction = 255, c34TransactionDelo = 325, c34Localisation = 395, c34Controle = 465, c34Facture = 535, c34LigneFacture = 605, c34DetailMontant = 675, c34LocalisationVas = 745;

        ArchEdge FanBulk(string to, double toY) => new()
        {
            From = "sil_bulk", To = to,
            Points = Pts((bulkRight, cBulk), (laneBulk, cBulk), (laneBulk, toY), (col1Left, toY))
        };

        ArchEdge Fan12(string from, double fromY, string to, double toY, string? color = null) => new()
        {
            From = from, To = to, Color = color,
            Points = Pts((col1Right, fromY), (lane12, fromY), (lane12, toY), (col2Left, toY))
        };

        ArchEdge Fan23(string from, double fromY, string to, double toY) => new()
        {
            From = from, To = to,
            Points = Pts((col2Right, fromY), (lane23, fromY), (lane23, toY), (col3Left, toY))
        };

        ArchEdge Fan34(string from, double fromY, string to, double toY) => new()
        {
            From = from, To = to,
            Points = Pts((col3Right, fromY), (lane34, fromY), (lane34, toY), (col4Left, toY))
        };

        return new ArchDiagram
        {
            Key = "sil",
            Title = "SIL / Bulk — reconstruction de session",
            W = 1650,
            H = 800,
            Nodes = new List<ArchNode>
            {
                new() { Id = "sil_bulk", X = 20, Y = 317, W = 200, H = 110, Cat = ArchCategory.Pipeline, Label = "Bulk" },

                new() { Id = "sil_service", X = 260, Y = 20, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_SERVICE" },
                new() { Id = "sil_stop", X = 260, Y = 128, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_STOP" },
                new() { Id = "sil_validation", X = 260, Y = 236, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_VALIDATION" },
                new() { Id = "sil_inspection", X = 260, Y = 344, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_INSPECTION" },
                new() { Id = "sil_order", X = 260, Y = 452, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_ORDER" },
                new() { Id = "sil_order_item", X = 260, Y = 560, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_ORDER_ITEM" },
                new() { Id = "sil_order_payment", X = 260, Y = 668, W = 200, H = 56, Cat = ArchCategory.Pipeline, Label = "T_SILR_ORDER_PAYMENT" },

                new() { Id = "sil2_session", X = 640, Y = 20, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_SESSION" },
                new() { Id = "sil2_mission", X = 640, Y = 90, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_MISSION" },
                new() { Id = "sil2_arret", X = 640, Y = 160, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_ARRET" },
                new() { Id = "sil2_transaction", X = 640, Y = 230, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_TRANSACTION" },
                new() { Id = "sil2_localisation", X = 640, Y = 300, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_LOCALISATION" },
                new() { Id = "sil2_controle", X = 640, Y = 370, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_CONTROLE" },
                new() { Id = "sil2_facture", X = 640, Y = 440, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_FACTURE" },
                new() { Id = "sil2_ligne_facture", X = 640, Y = 510, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_LIGNE_FACTURE" },
                new() { Id = "sil2_detail_montant", X = 640, Y = 580, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_DETAIL_MONTANT" },
                new() { Id = "sil2_localisation_vas", X = 640, Y = 650, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILR_LOCALISATION_VAS" },

                new() { Id = "sila_session", X = 1020, Y = 20, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_SESSION" },
                new() { Id = "sila_mission", X = 1020, Y = 90, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_MISSION" },
                new() { Id = "sila_arret", X = 1020, Y = 160, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_ARRET" },
                new() { Id = "sila_transaction", X = 1020, Y = 230, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_TRANSACTION" },
                new() { Id = "sila_transaction_delo", X = 1020, Y = 300, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_TRANSACTION_DELO" },
                new() { Id = "sila_localisation", X = 1020, Y = 370, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_LOCALISATION" },
                new() { Id = "sila_controle", X = 1020, Y = 440, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_CONTROLE" },
                new() { Id = "sila_facture", X = 1020, Y = 510, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_FACTURE" },
                new() { Id = "sila_ligne_facture", X = 1020, Y = 580, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_LIGNE_FACTURE" },
                new() { Id = "sila_detail_montant", X = 1020, Y = 650, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_DETAIL_MONTANT" },
                new() { Id = "sila_localisation_vas", X = 1020, Y = 720, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SILA_LOCALISATION_VAS" },

                new() { Id = "lgt_session", X = 1400, Y = 20, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_SESSION" },
                new() { Id = "lgt_mission", X = 1400, Y = 90, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_MISSION" },
                new() { Id = "lgt_arret", X = 1400, Y = 160, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_ARRET" },
                new() { Id = "lgt_transaction", X = 1400, Y = 230, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_TRANSACTION" },
                new() { Id = "lgt_transaction_delo", X = 1400, Y = 300, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_TRANSACTION_DELO" },
                new() { Id = "lgt_localisation", X = 1400, Y = 370, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_LOCALISATION" },
                new() { Id = "lgt_controle", X = 1400, Y = 440, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_CONTROLE" },
                new() { Id = "lgt_facture", X = 1400, Y = 510, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_FACTURE" },
                new() { Id = "lgt_ligne_facture", X = 1400, Y = 580, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_LIGNE_FACTURE" },
                new() { Id = "lgt_detail_montant", X = 1400, Y = 650, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_DETAIL_MONTANT" },
                new() { Id = "lgt_localisation_vas", X = 1400, Y = 720, W = 200, H = 50, Cat = ArchCategory.Pipeline, Label = "T_LOCALISATION_VAS" }
            },
            Edges = new List<ArchEdge>
            {
                // Bulk alimente les 7 tables brutes a partir des fichiers
                // XML extraits par UD Manager (datalake/ExtractionXML).
                FanBulk("sil_service", c1Service),
                FanBulk("sil_stop", c1Stop),
                FanBulk("sil_validation", c1Validation),
                FanBulk("sil_inspection", c1Inspection),
                FanBulk("sil_order", c1Order),
                FanBulk("sil_order_item", c1OrderItem),
                FanBulk("sil_order_payment", c1OrderPayment),

                // T_SILR1 -> T_SILR2 : la vraie logique métier, en couleur.
                Fan12("sil_service", c1Service, "sil2_session", c2Session),

                Fan12("sil_stop", c1Stop, "sil2_session", c2Session, "#3B48CC"),
                Fan12("sil_stop", c1Stop, "sil2_arret", c2Arret, "#3B48CC"),
                Fan12("sil_stop", c1Stop, "sil2_mission", c2Mission, "#3B48CC"),

                Fan12("sil_validation", c1Validation, "sil2_transaction", c2Transaction, "#E81313"),
                Fan12("sil_validation", c1Validation, "sil2_session", c2Session, "#E81313"),
                Fan12("sil_validation", c1Validation, "sil2_mission", c2Mission, "#E81313"),
                Fan12("sil_validation", c1Validation, "sil2_arret", c2Arret, "#E81313"),

                Fan12("sil_inspection", c1Inspection, "sil2_session", c2Session, "#008A0E"),
                Fan12("sil_inspection", c1Inspection, "sil2_controle", c2Controle, "#008A0E"),
                Fan12("sil_inspection", c1Inspection, "sil2_localisation", c2Localisation, "#008A0E"),

                Fan12("sil_order", c1Order, "sil2_facture", c2Facture, "#FFE342"),
                Fan12("sil_order", c1Order, "sil2_localisation_vas", c2LocalisationVas, "#FFE342"),
                Fan12("sil_order", c1Order, "sil2_session", c2Session, "#FFE342"),

                Fan12("sil_order_item", c1OrderItem, "sil2_ligne_facture", c2LigneFacture, "#CBC2A3"),
                Fan12("sil_order_item", c1OrderItem, "sil2_facture", c2Facture, "#CBC2A3"),
                Fan12("sil_order_item", c1OrderItem, "sil2_localisation_vas", c2LocalisationVas, "#CBC2A3"),

                Fan12("sil_order_payment", c1OrderPayment, "sil2_detail_montant", c2DetailMontant, "#5A6C86"),
                Fan12("sil_order_payment", c1OrderPayment, "sil2_facture", c2Facture, "#5A6C86"),
                Fan12("sil_order_payment", c1OrderPayment, "sil2_localisation_vas", c2LocalisationVas, "#5A6C86"),

                // T_SILR2 -> T_SILA : continuation un-a-un (une seule source
                // devient deux cibles pour TRANSACTION / TRANSACTION_DELO).
                Fan23("sil2_session", c2Session, "sila_session", c34Session),
                Fan23("sil2_mission", c2Mission, "sila_mission", c34Mission),
                Fan23("sil2_arret", c2Arret, "sila_arret", c34Arret),
                Fan23("sil2_transaction", c2Transaction, "sila_transaction", c34Transaction),
                Fan23("sil2_transaction", c2Transaction, "sila_transaction_delo", c34TransactionDelo),
                Fan23("sil2_localisation", c2Localisation, "sila_localisation", c34Localisation),
                Fan23("sil2_controle", c2Controle, "sila_controle", c34Controle),
                Fan23("sil2_facture", c2Facture, "sila_facture", c34Facture),
                Fan23("sil2_ligne_facture", c2LigneFacture, "sila_ligne_facture", c34LigneFacture),
                Fan23("sil2_detail_montant", c2DetailMontant, "sila_detail_montant", c34DetailMontant),
                Fan23("sil2_localisation_vas", c2LocalisationVas, "sila_localisation_vas", c34LocalisationVas),

                // T_SILA -> T_(LGT) : continuation un-a-un, donnée finale.
                Fan34("sila_session", c34Session, "lgt_session", c34Session),
                Fan34("sila_mission", c34Mission, "lgt_mission", c34Mission),
                Fan34("sila_arret", c34Arret, "lgt_arret", c34Arret),
                Fan34("sila_transaction", c34Transaction, "lgt_transaction", c34Transaction),
                Fan34("sila_transaction_delo", c34TransactionDelo, "lgt_transaction_delo", c34TransactionDelo),
                Fan34("sila_localisation", c34Localisation, "lgt_localisation", c34Localisation),
                Fan34("sila_controle", c34Controle, "lgt_controle", c34Controle),
                Fan34("sila_facture", c34Facture, "lgt_facture", c34Facture),
                Fan34("sila_ligne_facture", c34LigneFacture, "lgt_ligne_facture", c34LigneFacture),
                Fan34("sila_detail_montant", c34DetailMontant, "lgt_detail_montant", c34DetailMontant),
                Fan34("sila_localisation_vas", c34LocalisationVas, "lgt_localisation_vas", c34LocalisationVas)
            }
        };
    }

    // KubaPay's own back-office pipeline, picking up where the general
    // view's "udmanager -> fraud: SNS" edge leaves off: once a consolidated
    // UD is distributed by that SNS topic, the Financial branch stores it
    // and raises the business events (Finance: order.received; Contract:
    // validation.received) that WebHook then redistributes to its
    // subscribers. Sourced directly from Confluence pages documenting this
    // exact pipeline (DynamoDB table names, the CchIntegration Lambda, the
    // S3 financialdomain bucket layout), not reconstructed from memory.
    // The PV (procès-verbal / contrôle) path is separate from the UD/
    // WebHook flow above -- a PV never goes through WebHook at all. It
    // starts at the PDC (the PAX in control mode) and reaches Titan via
    // the same Concentrateur public / Serveur FLOW / S3 relay already
    // summarized in kp_titan's own text (sourced from "AWS -
    // Interfaçage Titan avec KP 1.2" and "Titan Fraud : explication et
    // fonctionnement"); Concentrateur and FLOW do no business logic of
    // their own, just file relay (SyncBackPro), matching the source
    // pages' own description.
    private static ArchDiagram BuildKubapay() => new()
    {
        Key = "kubapay",
        Title = "KubaPay — back-office",
        W = 1300,
        H = 1010,
        Nodes = new List<ArchNode>
        {
            new() { Id = "kp_financial", X = 20, Y = 160, W = 240, H = 130, Cat = ArchCategory.Integration, Label = "S3 financialdomain\nOrder / Validation", DetailOptions = FinancialDetailOptions },
            new() { Id = "kp_contract", X = 20, Y = 310, W = 240, H = 130, Cat = ArchCategory.Hub, Label = "Domaine Contract\n(API + PostgreSQL)" },
            new() { Id = "kp_sbi", X = 20, Y = 460, W = 240, H = 60, Cat = ArchCategory.Pipeline, Label = "SBI" },
            new() { Id = "kp_sdh", X = 20, Y = 540, W = 240, H = 60, Cat = ArchCategory.Integration, Label = "SDH", DetailOptions = SdhDetailOptions },
            new() { Id = "kp_webhook", X = 320, Y = 160, W = 260, H = 130, Cat = ArchCategory.Hub, Label = "WebHook\nDynamoDB Webhook-Event / -Subscription" },
            new() { Id = "kp_cch", X = 660, Y = 20, W = 260, H = 100, Cat = ArchCategory.Report, Label = "CCH" },
            new() { Id = "kp_titan", X = 660, Y = 160, W = 260, H = 100, Cat = ArchCategory.KubaPay, Label = "Titan", DetailOptions = new List<ArchDetailOption> { new() { Label = "Règlement de PV en ligne", Detail = "fine_settlement" }, new() { Label = "Échanges fichiers Titan", Detail = "titan_files" } } },
            new() { Id = "kp_compensation", X = 660, Y = 300, W = 260, H = 100, Cat = ArchCategory.KubaPay, Label = "Compensation" },
            new() { Id = "kp_titan_pdc", X = 20, Y = 630, W = 150, H = 90, Cat = ArchCategory.Source, Label = "PDC\n(PV émis)" },
            new() { Id = "kp_titan_concentrateur", X = 200, Y = 630, W = 150, H = 90, Cat = ArchCategory.Integration, Label = "Concentrateur\npublic" },
            new() { Id = "kp_titan_flow", X = 380, Y = 630, W = 150, H = 90, Cat = ArchCategory.Integration, Label = "Serveur\nFLOW" },
            new() { Id = "kp_titan_s3", X = 560, Y = 630, W = 150, H = 90, Cat = ArchCategory.Integration, Label = "S3\nintégration" },
            new() { Id = "kp_titan_lambda", X = 740, Y = 630, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "Lambda\nFraudDomain-StartImportExport", Detail = "titan_files" },
            new() { Id = "kp_interopbroker", X = 320, Y = 790, W = 260, H = 180, Cat = ArchCategory.Hub, Label = "interopBroker\n(ABT)" },
            new() { Id = "kp_mticket", X = 780, Y = 790, W = 220, H = 80, Cat = ArchCategory.Partner, Label = "M-Ticket\n(MobeePass)", Detail = "mticket_purchase" },
            new() { Id = "kp_ubi", X = 780, Y = 890, W = 220, H = 80, Cat = ArchCategory.Partner, Label = "UBI" },
            new() { Id = "kp_export", X = 980, Y = 160, W = 280, H = 130, Cat = ArchCategory.Report, Label = "Export partenaire\n(flux CSV billettiques)", Detail = "kubapay_export" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "kp_financial", To = "kp_webhook", Points = Pts((260,225),(320,225)), Label = "order.received / validation.received", LabelX = 290, LabelY = 205 },
            new() { From = "kp_financial", To = "kp_contract", Points = Pts((100,290),(100,310)) },
            new() { From = "kp_contract", To = "kp_financial", Points = Pts((180,310),(180,290)), Label = "ID contrat (sync vente ↔ contrat)", LabelX = 300, LabelY = 300, PinLabel = true },
            new() { From = "kp_contract", To = "kp_sbi", Points = Pts((100,440),(100,460)), Dashed = true, Label = "référentiel (médias, CBT routier)", LabelX = 300, LabelY = 450, PinLabel = true },
            new() { From = "kp_contract", To = "kp_sdh", Points = Pts((260,420),(290,420),(290,570),(260,570)), Dashed = true, Label = "référentiel ferré", LabelX = 300, LabelY = 530, PinLabel = true },
            new() { From = "kp_sdh", To = "kp_financial", Points = Pts((260,560),(310,560),(310,270),(260,270)), Dashed = true, Label = "vente Ferré (webhook SDH)", LabelX = 380, LabelY = 400, PinLabel = true },
            new() { From = "kp_webhook", To = "kp_cch", Points = Pts((580,195),(620,195),(620,70),(660,70)), Label = "CchIntegration (Lambda)", LabelX = 620, LabelY = 150 },
            new() { From = "kp_webhook", To = "kp_titan", Points = Pts((580,225),(660,225)), Label = "Titan vente", LabelX = 605, LabelY = 245 },
            new() { From = "kp_webhook", To = "kp_compensation", Points = Pts((580,255),(620,255),(620,350),(660,350)) },
            new() { From = "kp_titan_pdc", To = "kp_titan_concentrateur", Points = Pts((170,675),(200,675)) },
            new() { From = "kp_titan_concentrateur", To = "kp_titan_flow", Points = Pts((350,675),(380,675)) },
            new() { From = "kp_titan_flow", To = "kp_titan_s3", Points = Pts((530,675),(560,675)) },
            new() { From = "kp_titan_s3", To = "kp_titan_lambda", Points = Pts((710,675),(740,675)) },
            new() { From = "kp_titan_lambda", To = "kp_titan", Points = Pts((940,630),(940,210),(920,210)) },
            new() { From = "kp_mticket", To = "kp_interopbroker", Points = Pts((780,815),(580,815)), Label = "vente / validation", LabelX = 680, LabelY = 815, PinLabel = true },
            new() { From = "kp_interopbroker", To = "kp_mticket", Points = Pts((580,855),(780,855)), Label = "diffusion (webhook)", LabelX = 680, LabelY = 855, PinLabel = true },
            new() { From = "kp_ubi", To = "kp_interopbroker", Points = Pts((780,910),(580,910)) },
            new() { From = "kp_interopbroker", To = "kp_ubi", Points = Pts((580,950),(780,950)) },
            new() { From = "kp_mticket", To = "kp_cch", Points = Pts((1000,805),(1060,805),(1060,70),(920,70)), Dashed = true, Label = "connexion directe (recettes)", LabelX = 1090, LabelY = 350, PinLabel = true },
            new() { From = "kp_contract", To = "kp_export", Points = Pts((260,375),(620,375),(620,140),(980,140),(980,160)), Dashed = true, Label = "+ Finance, Client, Exploitation, Openpayment (voir le détail)", LabelX = 800, LabelY = 125, PinLabel = true }
        }
    };

    // Partner-facing data export (Stoplight technical doc "KubaPay data-flow",
    // pages "Spécifications générales" and "Architecture et règles de
    // gestion des données billettiques") -- distinct from Analytic
    // (Kuba's own BI pipeline): flat CSV files per domain, deposited daily
    // in a dedicated per-tenant S3 bucket, for the partner to import
    // themselves. No single confirmed source component for every domain
    // (it spans Contract, Finance, Client, Exploitation and Open Payment),
    // so the fan-in from kp_contract in BuildKubapay() is illustrative, not
    // the full picture -- kept at domain-group level here, not a full
    // entity-relationship diagram (too dense to stay readable).
    private static ArchDiagram BuildKubapayExport() => new()
    {
        Key = "kubapay_export",
        Title = "Export partenaire — flux CSV billettiques",
        W = 1300,
        H = 740,
        Nodes = new List<ArchNode>
        {
            new() { Id = "kpe_client", X = 20, Y = 150, W = 200, H = 130, Cat = ArchCategory.Source, Label = "Client\nCustomer, Profile" },
            new() { Id = "kpe_contract", X = 250, Y = 150, W = 220, H = 130, Cat = ArchCategory.Source, Label = "Contrat-Média\nContract, Media, Usage" },
            new() { Id = "kpe_exploitation", X = 500, Y = 150, W = 220, H = 130, Cat = ArchCategory.Source, Label = "Exploitation\nUser, Session, Validation, Inspection" },
            new() { Id = "kpe_finance", X = 750, Y = 150, W = 220, H = 130, Cat = ArchCategory.Source, Label = "Finance\nOrder, Régularisation, Prélèvement, CB" },
            new() { Id = "kpe_openpayment", X = 1000, Y = 150, W = 230, H = 130, Cat = ArchCategory.Source, Label = "Openpayment\nMicropayments, Authorisations, Settlements", Detail = "openpayment_emv" },
            new() { Id = "kpe_generation", X = 490, Y = 320, W = 320, H = 110, Cat = ArchCategory.Hub, Label = "Génération quotidienne\nCSV versionné (complet ou différentiel)" },
            new() { Id = "kpe_s3", X = 560, Y = 480, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "S3 partenaire\n(bucket dédié par tenant)" },
            new() { Id = "kpe_partner", X = 560, Y = 620, W = 220, H = 90, Cat = ArchCategory.Partner, Label = "Partenaire\n(import à sa charge)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "kpe_client", To = "kpe_generation", Points = Pts((120,280),(120,295),(530,295),(530,320)) },
            new() { From = "kpe_contract", To = "kpe_generation", Points = Pts((360,280),(360,295),(590,295),(590,320)) },
            new() { From = "kpe_exploitation", To = "kpe_generation", Points = Pts((610,280),(610,300),(650,300),(650,320)), Label = "export quotidien (par domaine)", LabelX = 650, LabelY = 305, PinLabel = true },
            new() { From = "kpe_finance", To = "kpe_generation", Points = Pts((860,280),(860,295),(710,295),(710,320)) },
            new() { From = "kpe_openpayment", To = "kpe_generation", Points = Pts((1115,280),(1115,295),(770,295),(770,320)) },
            new() { From = "kpe_generation", To = "kpe_s3", Points = Pts((670,430),(670,480)), Label = "<tenant>_<flux>_v<version>_<seq>_<date>.csv", LabelX = 670, LabelY = 455, PinLabel = true },
            new() { From = "kpe_s3", To = "kpe_partner", Points = Pts((670,570),(670,620)), Label = "import (ordre de séquence à respecter)", LabelX = 670, LabelY = 595, PinLabel = true }
        }
    };

    // Openpayment (tap EMV) detailed data model -- sourced from the ERD the
    // user shared (Stoplight doc "Architecture et règles de gestion des
    // données Open Payment", page not fetchable from here: 404 on the
    // public link, likely auth-gated). Field lists and the 7 entities are
    // read directly off that diagram. Cardinalities are only set
    // (FromCardinality/ToCardinality = "1"/"N") on the two joins where the
    // ERD itself shows the shared field bolded (= primary key) on exactly
    // one side -- micropayments.micropayment_id, feeding both
    // micropaymentdevicetransactions and micropaymentadjustements. The
    // other three joins (aggregation_id, funding_source_vault_id,
    // funding_source_id) show no bolded owner on either side in the
    // source image, so their one/many direction isn't asserted here --
    // à confirmer auprès de l'utilisateur si besoin.
    private static ArchDiagram BuildOpenpaymentEmv() => new()
    {
        Key = "openpayment_emv",
        Title = "Openpayment (EMV) — modèle détaillé",
        W = 1700,
        H = 660,
        Nodes = new List<ArchNode>
        {
            new()
            {
                Id = "op_devicetransactions", X = 40, Y = 40, W = 300, H = 88, Cat = ArchCategory.Source,
                Label = "devicetransactions",
                Fields = new List<ArchField>
                {
                    new() { Name = "littlepay_transaction_id" },
                    new() { Name = "device_transaction_id", IsKey = true }
                }
            },
            new()
            {
                Id = "op_micropaymentdevicetransactions", X = 420, Y = 40, W = 320, H = 88, Cat = ArchCategory.Source,
                Label = "micropaymentdevicetransactions",
                Fields = new List<ArchField>
                {
                    new() { Name = "littlepay_transaction_id" },
                    new() { Name = "micropayment_id" }
                }
            },
            new()
            {
                Id = "op_micropayments", X = 420, Y = 220, W = 320, H = 116, Cat = ArchCategory.Hub,
                Label = "micropayments",
                Fields = new List<ArchField>
                {
                    new() { Name = "micropayment_id", IsKey = true },
                    new() { Name = "aggregation_id" },
                    new() { Name = "funding_source_vault_id" }
                }
            },
            new()
            {
                Id = "op_micropaymentadjustements", X = 860, Y = 220, W = 300, H = 60, Cat = ArchCategory.Source,
                Label = "micropaymentadjustements",
                Fields = new List<ArchField> { new() { Name = "micropayment_id" } }
            },
            new()
            {
                Id = "op_authorisations", X = 860, Y = 320, W = 300, H = 60, Cat = ArchCategory.Source,
                Label = "authorisations",
                Fields = new List<ArchField> { new() { Name = "aggregation_id" } }
            },
            new()
            {
                Id = "op_customerfundingsource", X = 860, Y = 460, W = 300, H = 88, Cat = ArchCategory.Source,
                Label = "customerfundingsource",
                Fields = new List<ArchField>
                {
                    new() { Name = "funding_source_vault_id" },
                    new() { Name = "funding_source_id" }
                }
            },
            new()
            {
                Id = "op_settlements", X = 1300, Y = 330, W = 300, H = 116, Cat = ArchCategory.Source,
                Label = "settlements",
                Fields = new List<ArchField>
                {
                    new() { Name = "settlement_id", IsKey = true },
                    new() { Name = "aggregation_id" },
                    new() { Name = "funding_source_id" }
                }
            }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "op_devicetransactions", To = "op_micropaymentdevicetransactions", Points = Pts((340,84),(420,84)), Label = "littlepay_transaction_id" },
            new() { From = "op_micropaymentdevicetransactions", To = "op_micropayments", Points = Pts((580,128),(580,220)), Label = "micropayment_id", FromCardinality = "N", ToCardinality = "1" },
            new() { From = "op_micropayments", To = "op_micropaymentadjustements", Points = Pts((740,278),(800,278),(800,250),(860,250)), Label = "micropayment_id", FromCardinality = "1", ToCardinality = "N" },
            new() { From = "op_micropayments", To = "op_authorisations", Points = Pts((740,278),(810,278),(810,350),(860,350)), Label = "aggregation_id" },
            new() { From = "op_micropayments", To = "op_customerfundingsource", Points = Pts((740,278),(820,278),(820,504),(860,504)), Label = "funding_source_vault_id" },
            new() { From = "op_authorisations", To = "op_settlements", Points = Pts((1160,350),(1230,350),(1230,388),(1300,388)), Label = "aggregation_id" },
            new() { From = "op_customerfundingsource", To = "op_settlements", Points = Pts((1160,504),(1240,504),(1240,388),(1300,388)), Label = "funding_source_id" }
        }
    };

    // SDH generic OSDM sales flow, sourced from a Stoplight sequence diagram
    // the user shared ("The typical OSDM sales flow in SDH"). Each node
    // collapses one request/response pair (the diagram's numbered steps
    // 1-2, 3-4, etc.) into a single box, same convention as
    // BuildApiSalesInternal's panier/produits/checkout chain -- this module
    // never draws literal two-lifeline sequence diagrams, every sequence
    // is a left-to-right chain of step boxes instead.
    private static ArchDiagram BuildSdhSalesOsdm() => new()
    {
        Key = "sdh_sales_osdm",
        Title = "SDH — Flux de vente OSDM (générique)",
        W = 1940,
        H = 400,
        Nodes = new List<ArchNode>
        {
            new() { Id = "sdho_offers", X = 20, Y = 150, W = 280, H = 130, Cat = ArchCategory.Pipeline, Label = "Génération des offres\nPOST /offers → Offers with offer parts" },
            new() { Id = "sdho_booking", X = 340, Y = 150, W = 280, H = 130, Cat = ArchCategory.Pipeline, Label = "Création du booking\nPOST /bookings → Booking (PREBOOKED)", Detail = "sdh_booking_lifecycle" },
            new() { Id = "sdho_passenger", X = 660, Y = 150, W = 280, H = 130, Cat = ArchCategory.Pipeline, Label = "MAJ passager (optionnel)\nPATCH /bookings/{id}/passengers/{passengerId}" },
            new() { Id = "sdho_purchaser", X = 980, Y = 150, W = 280, H = 130, Cat = ArchCategory.Pipeline, Label = "Ajout acheteur (optionnel)\nPATCH /bookings/{id}/purchaser" },
            new() { Id = "sdho_payment", X = 1300, Y = 150, W = 280, H = 130, Cat = ArchCategory.Pipeline, Label = "Ajout moyen de paiement\nPATCH /bookings/{id}" },
            new() { Id = "sdho_fulfillments", X = 1620, Y = 150, W = 280, H = 130, Cat = ArchCategory.Hub, Label = "Confirmation & génération des titres\nPOST /bookings/{id}/fulfillments → Fulfillments (FULFILLED, ou CONFIRMED → FULFILLED en V3)", Detail = "sdh_booking_lifecycle" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "sdho_offers", To = "sdho_booking", Points = Pts((300,215),(340,215)) },
            new() { From = "sdho_booking", To = "sdho_passenger", Points = Pts((620,215),(660,215)) },
            new() { From = "sdho_passenger", To = "sdho_purchaser", Points = Pts((940,215),(980,215)) },
            new() { From = "sdho_purchaser", To = "sdho_payment", Points = Pts((1260,215),(1300,215)) },
            new() { From = "sdho_payment", To = "sdho_fulfillments", Points = Pts((1580,215),(1620,215)) }
        }
    };

    // SDH's own current (V3) sales cycle -- same Stoplight page, "Current V3
    // Sales Cycle" diagram. Fewer round trips than the generic OSDM flow
    // above (passenger/purchaser folded into the booking creation call
    // itself), which is the actual contract SDH implements today.
    private static ArchDiagram BuildSdhSalesV3() => new()
    {
        Key = "sdh_sales_v3",
        Title = "SDH — Cycle de vente V3 (actuel)",
        W = 1720,
        H = 400,
        Nodes = new List<ArchNode>
        {
            new() { Id = "sdhv3_offers", X = 20, Y = 150, W = 300, H = 130, Cat = ArchCategory.Pipeline, Label = "Offres\nPOST /v3/offers → Offers and associated references" },
            new() { Id = "sdhv3_booking", X = 360, Y = 150, W = 300, H = 130, Cat = ArchCategory.Pipeline, Label = "Booking (passager + acheteur inclus)\nPOST /v3/bookings → Booking envelope + IDs générés", Detail = "sdh_booking_lifecycle" },
            new() { Id = "sdhv3_payment", X = 700, Y = 150, W = 300, H = 130, Cat = ArchCategory.Pipeline, Label = "Moyens de paiement\nPATCH /v3/bookings/{bookingId} (usedPaymentMethods) → Updated booking" },
            new() { Id = "sdhv3_fulfillments", X = 1040, Y = 150, W = 300, H = 130, Cat = ArchCategory.Hub, Label = "Fulfillments (génération asynchrone)\nPOST /v3/bookings/{bookingId}/fulfillments → 202 + collection", Detail = "sdh_booking_lifecycle" },
            new() { Id = "sdhv3_update", X = 1380, Y = 150, W = 300, H = 130, Cat = ArchCategory.Report, Label = "MAJ des fulfillments\nPATCH fulfillments (fulfillmentUpdates) → 200 + collection traitée" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "sdhv3_offers", To = "sdhv3_booking", Points = Pts((320,215),(360,215)) },
            new() { From = "sdhv3_booking", To = "sdhv3_payment", Points = Pts((660,215),(700,215)) },
            new() { From = "sdhv3_payment", To = "sdhv3_fulfillments", Points = Pts((1000,215),(1040,215)) },
            new() { From = "sdhv3_fulfillments", To = "sdhv3_update", Points = Pts((1340,215),(1380,215)) }
        }
    };

    // SDH booking part status lifecycle -- a state diagram, sourced from the
    // Stoplight page's own lifecycle schema + its accompanying note. Unlike
    // the sequence chains above, this one maps directly onto the existing
    // box/edge vocabulary (states = boxes, transitions = labeled edges), no
    // new diagram shape needed. The status applies to booking PARTS
    // (admissions, reservations, ancillaries), not the booking itself.
    private static ArchDiagram BuildSdhBookingLifecycle() => new()
    {
        Key = "sdh_booking_lifecycle",
        Title = "SDH — Cycle de vie d'un booking part",
        W = 900,
        H = 700,
        Nodes = new List<ArchNode>
        {
            new() { Id = "sdhl_prebooked", X = 380, Y = 40, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "PREBOOKED" },
            new() { Id = "sdhl_cancelled", X = 140, Y = 220, W = 220, H = 90, Cat = ArchCategory.Fraud, Label = "CANCELLED" },
            new() { Id = "sdhl_confirmed", X = 640, Y = 220, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "CONFIRMED" },
            new() { Id = "sdhl_fulfilled", X = 380, Y = 400, W = 220, H = 90, Cat = ArchCategory.Hub, Label = "FULFILLED", Detail = "sdh_refund_flow" },
            new() { Id = "sdhl_refunded", X = 380, Y = 560, W = 220, H = 90, Cat = ArchCategory.Report, Label = "REFUNDED" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "sdhl_prebooked", To = "sdhl_cancelled", Points = Pts((490,130),(490,170),(250,170),(250,220)), Label = "Annulation du booking", LabelX = 250, LabelY = 195 },
            new() { From = "sdhl_prebooked", To = "sdhl_confirmed", Points = Pts((490,130),(490,170),(750,170),(750,220)), Label = "POST /v3/.../fulfillments", LabelX = 750, LabelY = 195 },
            new() { From = "sdhl_prebooked", To = "sdhl_fulfilled", Points = Pts((490,130),(490,400)), Label = "POST /fulfillments (routes synchrones : non versionné, V1, V2)", LabelX = 490, LabelY = 265, PinLabel = true },
            new() { From = "sdhl_confirmed", To = "sdhl_fulfilled", Points = Pts((750,310),(750,350),(560,350),(560,400)), Label = "Génération terminée + PATCH /v3/.../fulfillments", LabelX = 750, LabelY = 335, PinLabel = true },
            new() { From = "sdhl_fulfilled", To = "sdhl_refunded", Points = Pts((490,490),(490,560)), Label = "Remboursement confirmé" }
        }
    };

    // SDH after-sales (refund) flow -- same Stoplight page, "After-Sales
    // Flow" section.
    private static ArchDiagram BuildSdhRefundFlow() => new()
    {
        Key = "sdh_refund_flow",
        Title = "SDH — Flux après-vente (remboursement)",
        W = 740,
        H = 400,
        Nodes = new List<ArchNode>
        {
            new() { Id = "sdhr_propose", X = 20, Y = 150, W = 320, H = 130, Cat = ArchCategory.Pipeline, Label = "Proposition de remboursement\nPOST /bookings/{id}/refund-offers → Refund Offer (PROPOSED)" },
            new() { Id = "sdhr_confirm", X = 380, Y = 150, W = 320, H = 130, Cat = ArchCategory.Report, Label = "Confirmation du remboursement\nPATCH /bookings/{id}/refund-offers/{refundId} → Refund (CONFIRMED)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "sdhr_propose", To = "sdhr_confirm", Points = Pts((340,215),(380,215)) }
        }
    };

    // Online fine payment (eBoutique), sourced from a Sale API + Fraud API
    // sequence diagram the user shared (Stoplight). Hooked under kp_titan
    // because its own text already describes a PV becoming "réglable en
    // billettique (TPV, eBoutique, DAT)" once passed through the fraud
    // interface (Titan being the example used elsewhere in this diagram) --
    // this view shows the online-payment mechanism itself, not a claim that
    // Titan exposes the Fraud API below directly.
    private static ArchDiagram BuildFineSettlement() => new()
    {
        Key = "fine_settlement",
        Title = "Règlement de PV en ligne (eBoutique)",
        W = 1250,
        H = 620,
        Nodes = new List<ArchNode>
        {
            new() { Id = "fs_with_interface", X = 20, Y = 10, W = 260, H = 100, Cat = ArchCategory.Pipeline, Label = "Avec interface fraude\n(export puis réimport)" },
            new() { Id = "fs_without_interface", X = 300, Y = 10, W = 260, H = 100, Cat = ArchCategory.Pipeline, Label = "Sans interface\n(réglable dès l'export)" },
            new() { Id = "fs_eboutique", X = 20, Y = 150, W = 220, H = 100, Cat = ArchCategory.Source, Label = "eBoutique\n(n° PV + date de naissance)" },
            new() { Id = "fs_fraudapi", X = 300, Y = 150, W = 260, H = 100, Cat = ArchCategory.Integration, Label = "Fraud API\nGet fines (n° PV, naissance, société)" },
            new() { Id = "fs_notfound", X = 20, Y = 320, W = 220, H = 90, Cat = ArchCategory.Fraud, Label = "Aucun PV trouvé" },
            new() { Id = "fs_multiple", X = 280, Y = 320, W = 260, H = 90, Cat = ArchCategory.Fraud, Label = "Plusieurs PV trouvés\n(non réglable en ligne)" },
            new() { Id = "fs_found", X = 580, Y = 320, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Un PV trouvé\n(+ montant)" },
            new() { Id = "fs_products", X = 570, Y = 470, W = 240, H = 100, Cat = ArchCategory.Pipeline, Label = "Sale API\nGET Products (sellable=true)" },
            new() { Id = "fs_saleflow", X = 880, Y = 460, W = 300, H = 120, Cat = ArchCategory.Hub, Label = "Flux Sale API\n(Items: specificData=fineSettlement, fineId)", Detail = "api_sales_internal", DetailSelect = "as_produits" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "fs_with_interface", To = "fs_fraudapi", Points = Pts((150,110),(150,130),(350,130),(350,150)), Label = "devient réglable en billettique", LabelX = 150, LabelY = 122, PinLabel = true },
            new() { From = "fs_without_interface", To = "fs_fraudapi", Points = Pts((430,110),(430,150)), Label = "réglable immédiatement", LabelX = 490, LabelY = 122, PinLabel = true },
            new() { From = "fs_eboutique", To = "fs_fraudapi", Points = Pts((240,200),(300,200)), Label = "n° PV, date de naissance, société", LabelX = 270, LabelY = 110, PinLabel = true },
            new() { From = "fs_fraudapi", To = "fs_notfound", Points = Pts((340,250),(340,285),(130,285),(130,320)), Dashed = true, Label = "aucun PV", LabelX = 235, LabelY = 300, PinLabel = true },
            new() { From = "fs_fraudapi", To = "fs_multiple", Points = Pts((410,250),(410,320)), Dashed = true, Label = "plusieurs PV", LabelX = 430, LabelY = 285, PinLabel = true },
            new() { From = "fs_fraudapi", To = "fs_found", Points = Pts((480,250),(480,285),(690,285),(690,320)), Label = "un seul PV (+ montant)", LabelX = 600, LabelY = 300, PinLabel = true },
            new() { From = "fs_found", To = "fs_products", Points = Pts((690,410),(690,470)) },
            new() { From = "fs_products", To = "fs_saleflow", Points = Pts((810,520),(880,520)), Label = "produit FinePayment (même société que controleLineCompany)", LabelX = 845, LabelY = 430, PinLabel = true }
        }
    };

    // Titan Fraudes file exchange, sourced from a detailed functional spec
    // PDF the user shared ("Interface FRAUDE TITAN FRAUDES", KubaPay 1.2).
    // Confirms/names 5 flows that match the already-documented AWS Lambda's
    // own naming (Inspections/Fines/SettledFines exports, Fines/OffenderBase
    // imports): Export Sessions de Contrôle = Inspections, Export des PV =
    // Fines (export), Import PV à régler = Fines (import), Export Règlement
    // PV = SettledFines, Import BDD Fraudeurs = OffenderBase. The spec also
    // documents two more flows (Export Base Adresses, Import Base Client)
    // that are PDC-side reference data, NOT part of the Titan exchange --
    // the document doesn't say whether these share the same AWS Lambda, so
    // they're kept visually separate and the text says so explicitly.
    // Deliberately kept at named-flow level, not full CSV field detail (like
    // the Calypso CodeImage table, too dense to stay readable as boxes).
    private static ArchDiagram BuildTitanFiles() => new()
    {
        Key = "titan_files",
        Title = "Titan Fraudes — échanges fichiers",
        W = 1200,
        H = 800,
        Nodes = new List<ArchNode>
        {
            new() { Id = "tf_kuba", X = 20, Y = 20, W = 240, H = 550, Cat = ArchCategory.Source, Label = "Système billettique\n(Kuba)" },
            new() { Id = "tf_titan", X = 900, Y = 20, W = 240, H = 550, Cat = ArchCategory.Partner, Label = "Titan Fraudes" },
            new() { Id = "tf_pdc", X = 460, Y = 650, W = 240, H = 100, Cat = ArchCategory.Integration, Label = "PDC\n(aide à la saisie)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "tf_titan", To = "tf_kuba", Points = Pts((900,80),(260,80)), Label = "Import BDD Fraudeurs (quotidien)", LabelX = 580, LabelY = 65 },
            new() { From = "tf_kuba", To = "tf_titan", Points = Pts((260,180),(900,180)), Label = "Export des PV (+ images)", LabelX = 580, LabelY = 165 },
            new() { From = "tf_titan", To = "tf_kuba", Points = Pts((900,280),(260,280)), Label = "Import PV à régler (PV_EN_COURS, quotidien)", LabelX = 580, LabelY = 265 },
            new() { From = "tf_kuba", To = "tf_titan", Points = Pts((260,380),(900,380)), Label = "Export Règlement PV (quotidien, hors paiement PDC)", LabelX = 580, LabelY = 365 },
            new() { From = "tf_kuba", To = "tf_titan", Points = Pts((260,480),(900,480)), Label = "Export Sessions de Contrôle", LabelX = 580, LabelY = 465 },
            new() { From = "tf_kuba", To = "tf_pdc", Points = Pts((140,570),(140,700),(460,700)), Label = "Export Base Adresses (hors Titan)", LabelX = 300, LabelY = 685, PinLabel = true },
            new() { From = "tf_kuba", To = "tf_pdc", Points = Pts((180,570),(180,730),(460,730)), Dashed = true, Label = "Import Base Client (optionnel, hors Titan)", LabelX = 300, LabelY = 745, PinLabel = true }
        }
    };

    // Postpaid product payment by SEPA direct debit, sourced from a "postpaid
    // product" Sale API sequence diagram the user shared (Stoplight).
    // Hooked under as_paiement in api_sales_internal, since it is a
    // payment-method-specific elaboration of that one step. "OC" appears in
    // the source sequence without being expanded there -- kept as-is rather
    // than guessed.
    private static ArchDiagram BuildSepaDirectDebit() => new()
    {
        Key = "sepa_direct_debit",
        Title = "Paiement par prélèvement SEPA (produit postpayé)",
        W = 1400,
        H = 460,
        Nodes = new List<ArchNode>
        {
            new() { Id = "sdd_directdebit", X = 20, Y = 150, W = 260, H = 100, Cat = ArchCategory.Pipeline, Label = "Paiement DirectDebit\n(POST Payments: DirectDebit, OC, payer, Item id)" },
            new() { Id = "sdd_mandate", X = 310, Y = 150, W = 240, H = 100, Cat = ArchCategory.Pipeline, Label = "Mandat SEPA\n(POST Payments/{id}/SepaMandate)" },
            new() { Id = "sdd_signature", X = 580, Y = 150, W = 240, H = 100, Cat = ArchCategory.Pipeline, Label = "Affichage + impression\ndu mandat (demande de signature)" },
            new() { Id = "sdd_upload", X = 580, Y = 320, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Upload signature manuscrite\n(scan du mandat)" },
            new() { Id = "sdd_sign", X = 830, Y = 320, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Confirmation signature\n(SepaMandate/Sign)" },
            new() { Id = "sdd_immediate", X = 850, Y = 150, W = 240, H = 100, Cat = ArchCategory.Pipeline, Label = "Paiement immédiat optionnel\n(bank card, price, payer)" },
            new() { Id = "sdd_commande", X = 1120, Y = 140, W = 220, H = 120, Cat = ArchCategory.Hub, Label = "Commande\n(POST Checkouts/Orders)", Detail = "api_sales_internal", DetailSelect = "as_commande" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "sdd_directdebit", To = "sdd_mandate", Points = Pts((280,200),(310,200)) },
            new() { From = "sdd_mandate", To = "sdd_signature", Points = Pts((550,200),(580,200)) },
            new() { From = "sdd_signature", To = "sdd_upload", Points = Pts((700,250),(700,320)), Dashed = true, Label = "si signature manuscrite (scan à fournir)", LabelX = 700, LabelY = 285, PinLabel = true },
            new() { From = "sdd_upload", To = "sdd_sign", Points = Pts((800,365),(830,365)) },
            new() { From = "sdd_sign", To = "sdd_immediate", Points = Pts((940,320),(940,285),(970,285),(970,250)), Dashed = true },
            new() { From = "sdd_signature", To = "sdd_immediate", Points = Pts((820,200),(850,200)) },
            new() { From = "sdd_immediate", To = "sdd_commande", Points = Pts((1090,200),(1120,200)) }
        }
    };

    // M-Ticket (MobeePass) barcode ticket purchase, sourced from an "achat
    // mticket" Sale API sequence diagram the user shared (Stoplight). Hooked
    // under kp_mticket: confirmed by the user to be the same M-Ticket
    // partner, selling this particular ticket type (Barcode) directly
    // through Kuba's own Sale API rather than its own sales engine, with a
    // dedicated eTicket API handling activation/consumption.
    private static ArchDiagram BuildMticketPurchase() => new()
    {
        Key = "mticket_purchase",
        Title = "M-Ticket (MobeePass) — achat et activation du billet",
        W = 1660,
        H = 400,
        Nodes = new List<ArchNode>
        {
            new() { Id = "mt_app", X = 20, Y = 150, W = 200, H = 100, Cat = ArchCategory.Source, Label = "Application mobile\n(MobeePass)" },
            new() { Id = "mt_saleflow", X = 260, Y = 140, W = 280, H = 120, Cat = ArchCategory.Hub, Label = "Flux Sale API\n(GET Products media-type=Barcode)", Detail = "api_sales_internal", DetailSelect = "as_produits" },
            new() { Id = "mt_wallet", X = 580, Y = 150, W = 220, H = 100, Cat = ArchCategory.Pipeline, Label = "Portefeuille de codes-barres\n(stockage local)" },
            new() { Id = "mt_activation", X = 840, Y = 150, W = 260, H = 100, Cat = ArchCategory.Pipeline, Label = "Activation du billet\n(POST Barcode/Barcodes/{id}/Activation)" },
            new() { Id = "mt_eticket", X = 1140, Y = 150, W = 220, H = 100, Cat = ArchCategory.Integration, Label = "eTicket API\nGET Barcode/Barcodes/{id}" },
            new() { Id = "mt_display", X = 1400, Y = 150, W = 220, H = 100, Cat = ArchCategory.Pipeline, Label = "Affichage du billet\n(stockage, consommation)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "mt_app", To = "mt_saleflow", Points = Pts((220,200),(260,200)), Label = "achat (produit code-barres)", LabelX = 240, LabelY = 110, PinLabel = true },
            new() { From = "mt_saleflow", To = "mt_wallet", Points = Pts((540,200),(580,200)), Label = "Order id + barcode ids", LabelX = 560, LabelY = 110, PinLabel = true },
            new() { From = "mt_wallet", To = "mt_activation", Points = Pts((800,200),(840,200)), Label = "à la demande de consommation", LabelX = 820, LabelY = 285, PinLabel = true },
            new() { From = "mt_activation", To = "mt_eticket", Points = Pts((1100,200),(1140,200)), Label = "selon le booléen consumed renvoyé", LabelX = 1120, LabelY = 110, PinLabel = true },
            new() { From = "mt_eticket", To = "mt_display", Points = Pts((1360,200),(1400,200)) }
        }
    };

    // CCH runs its own calcul (répartition) engine on its own AWS account
    // (Aurora PostgreSQL), separate from both UD Manager and Analytic.
    // Répartition (the calcul) always happens and feeds the ETL/reporting
    // side; ventilation (the actual money movement) only happens for
    // bank-processed orders, via the banking partner eZyness -- numéraire
    // (cash) orders are only ever calculated, redistribution staying
    // manual client-side (see kp_cch's own text). Sourced from the CCH
    // CDK deployment runbook ("Mise à jour des CDK pour CCH").
    private static ArchDiagram BuildCch() => new()
    {
        Key = "cch",
        Title = "CCH — détail AWS",
        W = 1220,
        H = 240,
        Nodes = new List<ArchNode>
        {
            new() { Id = "cch_aurora", X = 20, Y = 70, W = 220, H = 100, Cat = ArchCategory.Integration, Label = "Aurora PostgreSQL\ncch-prd-aurora-pgsql-cch" },
            new() { Id = "cch_ezyness", X = 300, Y = 10, W = 220, H = 90, Cat = ArchCategory.Report, Label = "eZyness\n(Banque Postale)" },
            new() { Id = "cch_glue", X = 300, Y = 130, W = 220, H = 100, Cat = ArchCategory.Integration, Label = "AWS Glue\ncch_dimensions / _distributions_facts…" },
            new() { Id = "cch_redshift", X = 600, Y = 130, W = 280, H = 100, Cat = ArchCategory.Report, Label = "Redshift kp-prd-redshift-reporting\nschéma cch_prod_reporting" },
            new() { Id = "cch_quicksight", X = 960, Y = 130, W = 240, H = 100, Cat = ArchCategory.Report, Label = "QuickSight\nrapports de répartition par tenant" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "cch_aurora", To = "cch_ezyness", Points = Pts((180,70),(180,55),(300,55)), Label = "ventilation (CB)", LabelX = 200, LabelY = 40 },
            new() { From = "cch_aurora", To = "cch_glue", Points = Pts((240,150),(270,150),(270,180),(300,180)), Label = "répartition", LabelX = 255, LabelY = 190 },
            new() { From = "cch_glue", To = "cch_redshift", Points = Pts((520,180),(600,180)) },
            new() { From = "cch_redshift", To = "cch_quicksight", Points = Pts((880,180),(960,180)) }
        }
    };

    // WS Vente and SDD are two separate legacy components, not two names
    // for the same thing -- confirmed by the user directly, and matching
    // the reference Lucidchart ("Cycle de vie d'une UD Vente_Validation_
    // Contrôle"): WS Vente (VIX_Sale) is an IIS webservice on the COM
    // server, called by the TPV for the sale itself (up to KP1.2 2303) --
    // forwarded to Prepare+ as XML, or straight to UD Manager as JSON when
    // the NewUdManager option is set (the Lucidchart draws both). SDD is a
    // separate executable on the Flow Server (not a webservice) that
    // turns the TPV's other outgoing flows (accusés, image carte, alarmes)
    // into XML for Prepare+ to transform, bulk and integrate, and pushes
    // the gamme tarifaire/paramétrage/VPC batch back to the TPV over
    // SyncBackPro/SFTP (flows literally named "SDD vers TPV<n>" / "TPV
    // vers SDD" in the ops runbooks). The VPC (vente par correspondance)
    // acknowledgements ride on that same SDD "accusés" stream -- confirmed
    // by the full VPC technical spec (section "Intégration par Prepare"):
    // Prepare extracts the VPC-specific entries from the stats file,
    // generates a CSV, and a dedicated integration component files it as
    // treated/error before looping back towards SDD/SBI to update the
    // VPC's status. Separately, PDC control stats (PV, infractions) reach
    // Prepare+ directly and become their own "UD Control", alongside "UD
    // vente" -- two distinct hand-offs to UD Manager, drawn below as a
    // single merged edge (ArchitectureView's EdgeLabelKey assumes no two
    // edges share the same From/To, so a second Prepare+ -> UD Manager
    // edge couldn't carry its own custom label).
    private static ArchDiagram BuildWsVente() => new()
    {
        Key = "wsvente",
        Title = "WS Vente (legacy) — détail",
        W = 1620,
        H = 760,
        Nodes = new List<ArchNode>
        {
            new() { Id = "wv_wsvente", X = 440, Y = 0, W = 220, H = 140, Cat = ArchCategory.Pipeline, Label = "WS Vente\n(webservice IIS, COM)" },
            new() { Id = "wv_tpv", X = 20, Y = 260, W = 160, H = 200, Cat = ArchCategory.Source, Label = "TPV", Detail = "vpc_cycle" },
            new() { Id = "wv_sdd", X = 440, Y = 220, W = 220, H = 280, Cat = ArchCategory.Pipeline, Label = "SDD\n(exécutable, Flow Server)" },
            new() { Id = "wv_prepare", X = 900, Y = 220, W = 200, H = 280, Cat = ArchCategory.Pipeline, Label = "Prepare+", Detail = "prepare", DetailSelect = "pp_prepare" },
            new() { Id = "wv_udmanager", X = 1340, Y = 260, W = 200, H = 200, Cat = ArchCategory.Hub, Label = "UD Manager" },
            new() { Id = "wv_tpvs", X = 20, Y = 600, W = 220, H = 100, Cat = ArchCategory.Source, Label = "TPVS" },
            new() { Id = "wv_pdc", X = 420, Y = 600, W = 220, H = 100, Cat = ArchCategory.Source, Label = "PDC\n(contrôle)" },
            new() { Id = "wv_emb", X = 820, Y = 600, W = 220, H = 100, Cat = ArchCategory.Source, Label = "EMB\n(pupitres, valideurs)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "wv_tpv", To = "wv_wsvente", Points = Pts((100,260),(100,180),(550,180),(550,140)), Label = "vente (≤2303)", LabelX = 325, LabelY = 165, PinLabel = true },
            new() { From = "wv_wsvente", To = "wv_prepare", Points = Pts((600,140),(600,180),(1000,180),(1000,220)), Label = "XML", LabelX = 800, LabelY = 165, PinLabel = true },
            new() { From = "wv_wsvente", To = "wv_udmanager", Points = Pts((660,100),(1440,100),(1440,260)), Label = "JSON (option NewUdManager)", LabelX = 1050, LabelY = 85, PinLabel = true },
            new() { From = "wv_tpv", To = "wv_sdd", Points = Pts((180,320),(440,320)), Label = "accusés, image carte, alarmes", LabelX = 310, LabelY = 300, PinLabel = true },
            new() { From = "wv_sdd", To = "wv_tpv", Points = Pts((440,400),(180,400)), Label = "gamme tarifaire, paramétrage", LabelX = 310, LabelY = 420, PinLabel = true },
            new() { From = "wv_sdd", To = "wv_prepare", Points = Pts((660,280),(900,280)), Label = "XML (image carte, alarmes)", LabelX = 780, LabelY = 260, PinLabel = true },
            new() { From = "wv_prepare", To = "wv_sdd", Points = Pts((900,440),(660,440)), Label = "VPC (CSV, intégration dédiée)", LabelX = 780, LabelY = 460, PinLabel = true },
            new() { From = "wv_prepare", To = "wv_udmanager", Points = Pts((1100,360),(1340,360)), Label = "UD vente / UD Control", LabelX = 1220, LabelY = 340, PinLabel = true },
            new() { From = "wv_tpvs", To = "wv_prepare", Points = Pts((130,600),(130,520),(940,520),(940,500)), Label = "UD vente (direct)", LabelX = 300, LabelY = 505, PinLabel = true },
            new() { From = "wv_pdc", To = "wv_prepare", Points = Pts((530,600),(530,545),(1000,545),(1000,500)), Label = "stats de contrôle", LabelX = 530, LabelY = 530, PinLabel = true },
            new() { From = "wv_emb", To = "wv_prepare", Points = Pts((930,600),(930,570),(1060,570),(1060,500)), Label = "DATA_IN\\EMB", LabelX = 930, LabelY = 555, PinLabel = true }
        }
    };

    // GDS (Gestion des stocks) : webservice legacy optionnel (activé via le
    // flag BILAN_STOCK côté TPV, confirmé absent sur certains déploiements
    // comme Bretagne) pour le suivi des stocks physiques (titres, cartes...)
    // par localisation -- une personne ou un équipement de vente. Confirmé
    // hébergé sur le serveur on-premise APP -- distinct du COM qui porte WS
    // Vente et ses autres webservices legacy -- par l'utilisateur
    // directement. Ses mouvements de stock sont stockés dans SBI (tables
    // T_MOUVEMENT / T_MOUVEMENT_COMPLEXE, confirmées par la liste des
    // tables SBI), et la décrémentation est aussi automatique, déclenchée
    // par le système central lors de l'intégration d'une vente portant sur
    // un produit géré en stock -- indépendamment des mouvements manuels
    // décrits ici.
    private static ArchDiagram BuildGds() => new()
    {
        Key = "gds",
        Title = "GDS (gestion des stocks) — détail",
        W = 1400,
        H = 360,
        Nodes = new List<ArchNode>
        {
            new() { Id = "gds_localisation", X = 20, Y = 140, W = 220, H = 160, Cat = ArchCategory.Source, Label = "Localisation\n(personne ou équipement)" },
            new() { Id = "gds_ws", X = 560, Y = 140, W = 240, H = 160, Cat = ArchCategory.Pipeline, Label = "WS GDS\n(webservice IIS, serveur APP)" },
            new() { Id = "gds_sbi", X = 1080, Y = 140, W = 300, H = 160, Cat = ArchCategory.Pipeline, Label = "SBI\n(T_MOUVEMENT, T_MOUVEMENT_COMPLEXE)", Detail = "kubapay", DetailSelect = "kp_sbi" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "gds_localisation", To = "gds_ws", Points = Pts((240,200),(560,200)), Label = "approvisionnement, mouvement, inventaire", LabelX = 400, LabelY = 200, PinLabel = true },
            new() { From = "gds_ws", To = "gds_localisation", Points = Pts((560,260),(240,260)), Label = "état des stocks, bordereau", LabelX = 400, LabelY = 260, PinLabel = true },
            new() { From = "gds_ws", To = "gds_sbi", Points = Pts((800,220),(1080,220)), Label = "T_MOUVEMENT, T_MOUVEMENT_COMPLEXE", LabelX = 940, LabelY = 220, PinLabel = true }
        }
    };

    // WS Customer : autre webservice legacy colocalisé en IIS avec WS Vente
    // sur le serveur COM (confirmé par la table de fonctionnalités TPV KP
    // 1.2 et une page d'exploitation listant Sale/Customer/Media sur ce même
    // serveur). Deux chemins distincts et confirmés séparément par cette
    // même table : la recherche et la lecture/création/modification de la
    // fiche client passent par l'API Gateway vers WS Customer ; la recherche
    // société/agent/billettique, l'aide à la saisie d'adresse et les listes
    // de référence (civilité, statut marital...) passent par un service
    // local au TPV, qui comble aussi les champs billettique non couverts
    // par WS Customer. Deux versions de l'interface existent (REST,
    // actuelle ; SOAP, quasi plus utilisée sauf par le module VPC, gardée
    // pour rétrocompatibilité) -- confirmé par la doc technique du
    // webservice, qui montre aussi sa connexion directe à SBI (alias TNS
    // Oracle "EBRIO", le nom du socle d'origine pré-Kuba).
    private static ArchDiagram BuildWsCustomer() => new()
    {
        Key = "wscustomer",
        Title = "WS Customer (legacy) — détail",
        W = 1400,
        H = 480,
        Nodes = new List<ArchNode>
        {
            new() { Id = "wsc_tpv", X = 20, Y = 140, W = 180, H = 180, Cat = ArchCategory.Source, Label = "TPV" },
            new() { Id = "wsc_ws", X = 540, Y = 20, W = 260, H = 160, Cat = ArchCategory.Pipeline, Label = "WS Customer\n(webservice IIS, COM, REST + SOAP)" },
            new() { Id = "wsc_local", X = 540, Y = 300, W = 260, H = 160, Cat = ArchCategory.Pipeline, Label = "Service local TPV\n(société/agent, billettique)" },
            new() { Id = "wsc_sbi", X = 1060, Y = 20, W = 300, H = 160, Cat = ArchCategory.Pipeline, Label = "SBI\n(fiche client)", Detail = "kubapay", DetailSelect = "kp_sbi" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "wsc_tpv", To = "wsc_ws", Points = Pts((200,200),(370,200),(370,100),(540,100)), Label = "recherche / lecture / modif. client", LabelX = 370, LabelY = 185, PinLabel = true },
            new() { From = "wsc_tpv", To = "wsc_local", Points = Pts((200,280),(370,280),(370,380),(540,380)), Label = "société / agent / billettique", LabelX = 370, LabelY = 365, PinLabel = true },
            new() { From = "wsc_ws", To = "wsc_sbi", Points = Pts((800,100),(1060,100)), Label = "fiche client (SBI)", LabelX = 930, LabelY = 85, PinLabel = true }
        }
    };

    // WS Media : encore un autre webservice legacy colocalisé en IIS avec WS
    // Vente et WS Customer sur le serveur COM (même table de fonctionnalités
    // TPV KP 1.2, même page d'exploitation). Couvre, tous via l'API Gateway :
    // récupération du porteur d'une carte, son attribution, sa création
    // (doublée d'un accès direct à la base centrale) et la demande de mise
    // en liste noire -- l'acquittement de ces deux dernières et la liste des
    // supports à invalider repassent eux par SDD, hors de ce schéma.
    // Deuxième appelant, confirmé par la doc des variables d'environnement
    // du moteur de vente (WSSales) : celui-ci appelle aussi WS Media en
    // direct (serveur à serveur) lors d'une vente qui crée ou attribue un
    // média, indépendamment de l'appel TPV ci-dessous.
    private static ArchDiagram BuildWsMedia() => new()
    {
        Key = "wsmedia",
        Title = "WS Media (legacy) — détail",
        W = 1400,
        H = 360,
        Nodes = new List<ArchNode>
        {
            new() { Id = "wsm_tpv", X = 20, Y = 140, W = 180, H = 160, Cat = ArchCategory.Source, Label = "TPV" },
            new() { Id = "wsm_ws", X = 540, Y = 140, W = 260, H = 160, Cat = ArchCategory.Pipeline, Label = "WS Media\n(webservice IIS, COM)" },
            new() { Id = "wsm_sbi", X = 1060, Y = 140, W = 320, H = 160, Cat = ArchCategory.Pipeline, Label = "SBI\n(CRD, CRDCZONE, LISTENOIRE)", Detail = "kubapay", DetailSelect = "kp_sbi" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "wsm_tpv", To = "wsm_ws", Points = Pts((200,200),(540,200)), Label = "porteur, attribution, création, liste noire", LabelX = 370, LabelY = 200, PinLabel = true },
            new() { From = "wsm_ws", To = "wsm_sbi", Points = Pts((800,200),(1060,200)), Label = "CRD, CRDCZONE, LISTENOIRE", LabelX = 930, LabelY = 200, PinLabel = true }
        }
    };

    // Authentification (WS GA, "Gestion des Accès") : le service
    // d'authentification legacy déjà mentionné dans le détail WS Vente,
    // colocalisé en IIS sur le serveur COM -- confirmé par sa propre doc
    // technique. Une première méthode vérifie le couple login/mot de passe
    // en base (pas dans l'annuaire) et ouvre une session en mémoire (6h par
    // défaut) ; une seconde lit ensuite les rôles de l'utilisateur en base
    // puis les fait correspondre, via un annuaire LDAP dédié, aux web
    // méthodes autorisées. Rôle annexe, confirmé par d'autres méthodes du
    // même webservice : WS GA sert aussi de point de configuration
    // partagé, fournissant aux autres webservices legacy (Vente, Customer,
    // Media, GDS...) leurs propres informations de connexion base centrale
    // et annuaire LDAP. Les comptes qu'il gère sont aussi, aujourd'hui, ceux
    // que la page d'introduction Keycloak Kuba confirme vouloir
    // progressivement fédérer (SSO, JWT) pour les nouvelles applications
    // (CB2D, SDH, TPV Web) -- WS GA reste la référence pour les
    // applications legacy qui ne sont pas encore migrées.
    private static ArchDiagram BuildWsAuth() => new()
    {
        Key = "wsauth",
        Title = "Authentification (legacy) — détail",
        W = 1400,
        H = 480,
        Nodes = new List<ArchNode>
        {
            new() { Id = "wsa_tpv", X = 20, Y = 140, W = 180, H = 160, Cat = ArchCategory.Source, Label = "TPV" },
            new() { Id = "wsa_ga", X = 460, Y = 140, W = 260, H = 160, Cat = ArchCategory.Pipeline, Label = "WS GA\n(webservice IIS, COM)" },
            new() { Id = "wsa_sbi", X = 1000, Y = 20, W = 300, H = 160, Cat = ArchCategory.Pipeline, Label = "SBI\n(login, mot de passe)", Detail = "kubapay", DetailSelect = "kp_sbi" },
            new() { Id = "wsa_ldap", X = 1000, Y = 300, W = 300, H = 160, Cat = ArchCategory.Pipeline, Label = "Annuaire LDAP\n(partition dédiée)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "wsa_tpv", To = "wsa_ga", Points = Pts((200,220),(460,220)), Label = "login, mot de passe", LabelX = 330, LabelY = 220, PinLabel = true },
            new() { From = "wsa_ga", To = "wsa_sbi", Points = Pts((720,180),(860,180),(860,100),(1000,100)), Label = "vérification login/mot de passe", LabelX = 860, LabelY = 165, PinLabel = true },
            new() { From = "wsa_ga", To = "wsa_ldap", Points = Pts((720,260),(860,260),(860,380),(1000,380)), Label = "rôles → droits (web méthodes)", LabelX = 860, LabelY = 395, PinLabel = true }
        }
    };

    // PublicAPI : encore un webservice legacy colocalisé en IIS sur le
    // serveur COM (confirmé dans la même capture IIS que WS Vente/Customer/
    // Media). Contrairement à ceux-ci, c'est une façade REST, sécurisée par
    // OAuth2 (jeton via api-key + Bearer JWT, droits numérotés par
    // opération) -- son propre code source la place dans un dossier
    // "APIGateway" du socle partagé, et elle embarque des clients REST
    // typés vers plusieurs autres webservices legacy : Customer (fiche
    // client), Media (carte -- y compris mise en liste noire et jeton de
    // CB pour un rechargement à distance sans présence de la carte, un
    // peu comme la VPC déjà documentée côté WS Vente, sans confirmation
    // que ce soit le même mécanisme), RemoteSale (rechargement à distance
    // : liste des ventes en attente par média, historique, cycle demande
    // d'encodage puis accusé), Voucher/Order (achat en libre-service) et
    // FareCalculation (FCA : check-in/check-out/frais d'accès). Sourcée
    // depuis la documentation technique partagée du socle Vix/eBrio (projet
    // régional Afrique du Sud) -- contrairement à WS Vente/Customer/Media/
    // GA, aucun usage France/Kuba confirmé n'a été trouvé pour ce webservice
    // ; seule sa présence sur le serveur COM est confirmée pour ce
    // déploiement.
    private static ArchDiagram BuildWsPublicApi() => new()
    {
        Key = "wspublicapi",
        Title = "PublicAPI (legacy) — détail",
        W = 1400,
        H = 360,
        Nodes = new List<ArchNode>
        {
            new() { Id = "wpa_client", X = 20, Y = 140, W = 220, H = 160, Cat = ArchCategory.Source, Label = "Client externe\n(remote top-up)" },
            new() { Id = "wpa_api", X = 560, Y = 140, W = 260, H = 160, Cat = ArchCategory.Pipeline, Label = "WS PublicAPI\n(webservice IIS, COM, REST)" },
            new() { Id = "wpa_backend", X = 1120, Y = 140, W = 260, H = 160, Cat = ArchCategory.Pipeline, Label = "Webservices legacy\n(Customer, Media, FCA...)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "wpa_client", To = "wpa_api", Points = Pts((240,220),(560,220)), Label = "OAuth2 (token + appels REST)", LabelX = 400, LabelY = 220, PinLabel = true },
            new() { From = "wpa_api", To = "wpa_backend", Points = Pts((820,220),(1120,220)), Label = "Customer, Media, FCA (REST)", LabelX = 970, LabelY = 220, PinLabel = true }
        }
    };

    // WS QRV : encore un webservice legacy colocalisé en IIS sur le
    // serveur COM -- confirmé par la doc des variables d'environnement du
    // moteur de vente et, surtout, par une doc fonctionnelle dédiée
    // (équipe française) : il sert à vendre des billets 1 voyage
    // matérialisés par un QR code, sur le canal de vente mobile (traité
    // comme une boutique supplémentaire). WS Vente crée le ticket en base
    // (avec la méthode et la durée de validité à appliquer) puis le passe
    // en statut "à valider" lors de la vente -- produit et commande sont
    // alors auto-validés. Plus tard, une tierce partie (vraisemblablement
    // le canal mobile, pour obtenir le visuel à afficher) déclenche le
    // calcul des dates de validité définitives et la construction du
    // buffer du QR (format JWT), chiffré (chiffrement de
    // type Desfire) et le stocke en base -- un rejeu renvoie le même
    // buffer, sans reconstruction. Le webservice ne génère lui-même aucun
    // évènement de validation ; au moment d'un contrôle sur le terrain, ces
    // tickets sont comptés comme des correspondances (CP).
    private static ArchDiagram BuildWsQrv() => new()
    {
        Key = "wsqrv",
        Title = "WS QRV (legacy) — détail",
        W = 1400,
        H = 480,
        Nodes = new List<ArchNode>
        {
            new() { Id = "wq_vente", X = 20, Y = 20, W = 240, H = 160, Cat = ArchCategory.Source, Label = "WS Vente\n(vente mobile)" },
            new() { Id = "wq_tiers", X = 20, Y = 300, W = 240, H = 160, Cat = ArchCategory.Source, Label = "Tierce partie\n(génération du QR)" },
            new() { Id = "wq_qrv", X = 560, Y = 140, W = 280, H = 200, Cat = ArchCategory.Pipeline, Label = "WS QRV\n(webservice IIS, COM)" },
            new() { Id = "wq_sbi", X = 1100, Y = 160, W = 280, H = 160, Cat = ArchCategory.Pipeline, Label = "SBI\n(ticket QR, statut, buffer)", Detail = "kubapay", DetailSelect = "kp_sbi" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "wq_vente", To = "wq_qrv", Points = Pts((260,100),(410,100),(410,180),(560,180)), Label = "création + statut ticket QR", LabelX = 410, LabelY = 85, PinLabel = true },
            new() { From = "wq_tiers", To = "wq_qrv", Points = Pts((260,380),(410,380),(410,300),(560,300)), Label = "validation (génère le QR)", LabelX = 410, LabelY = 395, PinLabel = true },
            new() { From = "wq_qrv", To = "wq_sbi", Points = Pts((840,240),(1100,240)), Label = "ticket QR, statut, buffer crypté", LabelX = 970, LabelY = 240, PinLabel = true }
        }
    };

    // Prepare+ : détail confirmé par le Lucidchart de référence (page
    // "Prepare+") sur le cycle de vie d'une UD. Deux dossiers d'entrée
    // distincts : DATA_IN\TPV (déposé par SDD -- le flux TPV passe par SDD
    // avant Prepare+, confirmé par l'utilisateur ; voir le détail WS Vente
    // pour cette chaîne complète) et DATA_IN\EMB (déposé directement par
    // les équipements embarqués, sans intermédiaire). En sortie,
    // deux chemins confirmés, distincts : des fichiers "flat" (Val, Vte,
    // Ctl, Stop, Service) déposés directement dans le même bucket S3
    // datalake/In que la chaîne moderne (voir le détail UD Manager) --
    // c'est donc là qu'atterrit la chaîne legacy XML, en parallèle de
    // l'ingestion Lambda actuelle ; et un flux distinct (sigle "IC" non
    // confirmé, postpaiement, supervision) vers Bulk -- des données
    // administratives/de supervision, pas des UD de vente/validation/
    // contrôle, qui elles ne passent plus que par UD Manager aujourd'hui
    // (confirmé côté Bulk/SIL : "plus rien n'arrive directement de
    // Prepare+").
    private static ArchDiagram BuildPrepare() => new()
    {
        Key = "prepare",
        Title = "Prepare+ — détail",
        W = 1400,
        H = 480,
        Nodes = new List<ArchNode>
        {
            new() { Id = "pp_sdd", X = 20, Y = 20, W = 200, H = 160, Cat = ArchCategory.Pipeline, Label = "SDD\n(exécutable, Flow Server)" },
            new() { Id = "pp_emb", X = 20, Y = 300, W = 200, H = 160, Cat = ArchCategory.Source, Label = "EMB\n(pupitres, valideurs)" },
            new() { Id = "pp_prepare", X = 520, Y = 140, W = 320, H = 200, Cat = ArchCategory.Pipeline, Label = "Prepare+\n(DATA_IN\\TPV, DATA_IN\\EMB)" },
            new() { Id = "pp_udm_s3", X = 1080, Y = 20, W = 300, H = 160, Cat = ArchCategory.Integration, Label = "S3 UD Manager\ndatalake/In", Detail = "udm", DetailSelect = "udm_s3in" },
            new() { Id = "pp_bulk", X = 1080, Y = 300, W = 300, H = 160, Cat = ArchCategory.Pipeline, Label = "Bulk\n(IC, postpaiement, supervision)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "pp_sdd", To = "pp_prepare", Points = Pts((220,100),(370,100),(370,180),(520,180)), Label = "DATA_IN\\TPV", LabelX = 370, LabelY = 85, PinLabel = true },
            new() { From = "pp_emb", To = "pp_prepare", Points = Pts((220,380),(370,380),(370,300),(520,300)), Label = "DATA_IN\\EMB", LabelX = 370, LabelY = 395, PinLabel = true },
            new() { From = "pp_prepare", To = "pp_udm_s3", Points = Pts((840,180),(960,180),(960,100),(1080,100)), Label = "flat Val/Vte/Ctl/Stop/Service", LabelX = 960, LabelY = 165, PinLabel = true },
            new() { From = "pp_prepare", To = "pp_bulk", Points = Pts((840,300),(960,300),(960,380),(1080,380)), Label = "IC, postpaiement, supervision", LabelX = 960, LabelY = 395, PinLabel = true }
        }
    };

    // The PDC (Portable de Contrôle, a PAX in control mode) feeds two
    // completely independent chains -- confirmed via the WS Vente/Prepare+
    // research (control stats) and the Titan integration pages (raw PV
    // export), already shown split across the wsvente and kubapay views;
    // this one puts PDC's own two paths side by side. Top: control stats
    // (PV, infractions) -> Prepare+ -> UD Manager as "UD Control" -> SNS to
    // Fraud, which separately exports its own PostgreSQL data to S3.
    // Bottom: the Concentrateur public <-> Serveur FLOW <-> S3 <-> Lambda
    // FraudDomain-StartImportExport <-> Titan chain (AWS-side since CDK
    // 2502). TWICE CORRECTED, both times by the user sharing more detailed
    // Confluence sources: (1) a test scenario ("Titan Fraud : explication et
    // fonctionnement") showed the PV record content (Fines/SettledFines) is
    // read/written by the Lambda directly against the Fraud domain's Aurora
    // DB (fed via UD Manager -> SNS), not from a file the relay carries --
    // still true, see the pdc_fraud -> pdc_lambda edge. (2) A second page
    // ("AWS - Interfaçage Titan avec KP 1.2", exact folder paths + a daily
    // schedule down to the minute) showed the Concentrateur/FLOW/S3 relay
    // is NOT images-only as hypothesized after (1) -- it is the generic
    // bidirectional transport bridge AWS S3 <-> Titan (which has no direct
    // AWS access) for all 5 flows: images PV, fichier fraudeurs, PV à
    // régler (imports, ~13h-14h), PV émis/réglés + contrôles (exports,
    // ~03h-04h) -- plus a sixth leg, the encrypted fraudster DB result,
    // relayed back out not to Titan but to the PDC itself (~05h30). The
    // Lambda both reads this relay (imports) and writes to it (the CSV it
    // generated from Aurora, for export) -- content sourcing and file
    // transport are two separate, now both confirmed, mechanisms.
    private static ArchDiagram BuildPdc() => new()
    {
        Key = "pdc",
        Title = "PDC — contrôle, Fraud et PV",
        W = 1580,
        H = 700,
        Nodes = new List<ArchNode>
        {
            new() { Id = "pdc_device", X = 20, Y = 240, W = 200, H = 140, Cat = ArchCategory.Source, Label = "PDC\n(contrôle)" },
            new() { Id = "pdc_prepare", X = 300, Y = 90, W = 190, H = 90, Cat = ArchCategory.Pipeline, Label = "Prepare+", Detail = "prepare", DetailSelect = "pp_prepare" },
            new() { Id = "pdc_udmanager", X = 560, Y = 90, W = 200, H = 90, Cat = ArchCategory.Hub, Label = "UD Manager" },
            new() { Id = "pdc_fraud", X = 830, Y = 90, W = 200, H = 90, Cat = ArchCategory.Fraud, Label = "Fraud", Detail = "fraud_inspection", DetailSelect = "fi_sns" },
            new() { Id = "pdc_fraud_export", X = 1100, Y = 90, W = 240, H = 90, Cat = ArchCategory.Fraud, Label = "S3\nreporting-export-data" },
            new() { Id = "pdc_concentrateur", X = 300, Y = 460, W = 190, H = 90, Cat = ArchCategory.Integration, Label = "Concentrateur\npublic" },
            new() { Id = "pdc_flow", X = 560, Y = 460, W = 170, H = 90, Cat = ArchCategory.Integration, Label = "Serveur\nFLOW" },
            new() { Id = "pdc_s3", X = 790, Y = 460, W = 170, H = 90, Cat = ArchCategory.Integration, Label = "S3\nintégration" },
            new() { Id = "pdc_lambda", X = 1030, Y = 460, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "Lambda\nFraudDomain-StartImportExport", Detail = "titan_files" },
            new() { Id = "pdc_titan", X = 1320, Y = 460, W = 200, H = 90, Cat = ArchCategory.KubaPay, Label = "Titan", Detail = "titan_files" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "pdc_device", To = "pdc_prepare", Points = Pts((220,280),(260,280),(260,135),(300,135)), Label = "stats de contrôle", LabelX = 260, LabelY = 40, PinLabel = true },
            new() { From = "pdc_prepare", To = "pdc_udmanager", Points = Pts((490,135),(560,135)), Label = "UD Control (PV, infractions)", LabelX = 525, LabelY = 40, PinLabel = true },
            new() { From = "pdc_udmanager", To = "pdc_fraud", Points = Pts((760,135),(830,135)), Label = "SNS", LabelX = 795, LabelY = 40, PinLabel = true },
            new() { From = "pdc_fraud", To = "pdc_fraud_export", Points = Pts((1030,135),(1100,135)), Label = "export PostgreSQL → S3", LabelX = 1065, LabelY = 40, PinLabel = true },
            new() { From = "pdc_fraud", To = "pdc_lambda", Points = Pts((930,180),(930,420),(1140,420),(1140,460)), Label = "Fines / SettledFines (lues en base Aurora)", LabelX = 1030, LabelY = 405, PinLabel = true },
            new() { From = "pdc_device", To = "pdc_concentrateur", Points = Pts((220,340),(260,340),(260,505),(300,505)), Label = "images de PV brutes (SFTP, 13h00)", LabelX = 260, LabelY = 585, PinLabel = true },
            new() { From = "pdc_concentrateur", To = "pdc_flow", Points = Pts((490,505),(560,505)), Label = "relais bidirectionnel (zone tampon)", LabelX = 525, LabelY = 585, PinLabel = true },
            new() { From = "pdc_flow", To = "pdc_s3", Points = Pts((730,505),(790,505)) },
            new() { From = "pdc_s3", To = "pdc_lambda", Points = Pts((960,505),(1030,505)), Label = "import (fichier fraudeurs, PV à régler) / export (images, PV, contrôles, PV réglés)", LabelX = 995, LabelY = 585, PinLabel = true },
            new() { From = "pdc_lambda", To = "pdc_device", Points = Pts((1140,550),(1140,620),(120,620),(120,380)), Dashed = true, Label = "base fraudeurs chiffrée (via Concentrateur/FLOW, 05h25-05h30)", LabelX = 630, LabelY = 635, PinLabel = true },
            new() { From = "pdc_lambda", To = "pdc_titan", Points = Pts((1250,505),(1320,505)), Label = "StartImportExport (relayé via Concentrateur/FLOW, ~03h-04h)", LabelX = 1285, LabelY = 585, PinLabel = true }
        }
    };

    // Confirmé par une state machine Step Functions fournie par
    // l'utilisateur (domaine Fraud, type "inspection") : derrière le
    // nœud Fraud ci-dessus ("notifié via SNS"), un Lambda Validator reçoit
    // l'UD et fait deux choses en parallèle -- une sauvegarde brute dans
    // S3, et une vérification de statut. Succès -> un second Lambda
    // Consumer persiste en base Aurora (échec d'insertion -> file SQS
    // d'erreurs, comme un statut invalide) ; statut "Survey" -> ignoré
    // volontairement, sans persistance.
    private static ArchDiagram BuildFraudInspection() => new()
    {
        Key = "fraud_inspection",
        Title = "Fraud — Inspection (ingestion AWS)",
        W = 1200,
        H = 650,
        Nodes = new List<ArchNode>
        {
            new() { Id = "fi_sns", X = 20, Y = 180, W = 180, H = 90, Cat = ArchCategory.Source, Label = "SNS\ntopic-core-domain-inspection" },
            new() { Id = "fi_validator", X = 260, Y = 180, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nFraudDomain-UDValidator" },
            new() { Id = "fi_s3backup", X = 560, Y = 20, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "S3\nfrauddomain-inspection\n(IncomingData)" },
            new() { Id = "fi_consumer", X = 560, Y = 180, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nFraudDomain-UDConsumer" },
            new() { Id = "fi_survey", X = 560, Y = 340, W = 160, H = 70, Cat = ArchCategory.Fraud, Label = "Survey\n(ignoré)" },
            new() { Id = "fi_errors", X = 560, Y = 500, W = 240, H = 90, Cat = ArchCategory.Fraud, Label = "SQS\nfrauddomain-Inspection-errors" },
            new() { Id = "fi_aurora", X = 860, Y = 180, W = 200, H = 90, Cat = ArchCategory.Hub, Label = "Aurora\n(base Fraud)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "fi_sns", To = "fi_validator", Points = Pts((200,225),(260,225)) },
            new() { From = "fi_validator", To = "fi_s3backup", Points = Pts((360,180),(360,65),(560,65)), Label = "copie brute (toujours)", LabelX = 460, LabelY = 50, PinLabel = true },
            new() { From = "fi_validator", To = "fi_consumer", Points = Pts((460,225),(560,225)), Label = "Success", LabelX = 510, LabelY = 210, PinLabel = true },
            new() { From = "fi_validator", To = "fi_survey", Points = Pts((300,270),(300,375),(560,375)), Label = "Survey", LabelX = 430, LabelY = 360, PinLabel = true },
            new() { From = "fi_validator", To = "fi_errors", Points = Pts((280,270),(280,300),(140,300),(140,545),(560,545)), Label = "défaut (statut invalide)", LabelX = 350, LabelY = 528, PinLabel = true },
            new() { From = "fi_consumer", To = "fi_aurora", Points = Pts((760,225),(860,225)), Label = "OK", LabelX = 810, LabelY = 210, PinLabel = true },
            new() { From = "fi_consumer", To = "fi_errors", Points = Pts((740,270),(740,500)), Label = "échec Aurora", LabelX = 795, LabelY = 385, PinLabel = true }
        }
    };

    // Confirmé par une seconde state machine Step Functions fournie par
    // l'utilisateur (domaine Financial, type "validation") : le dépôt
    // S3 financialdomain/Validation (voir le détail KubaPay) déclenche une
    // chaîne linéaire de 3 Lambda -- Validator, IntegrationOperation,
    // EventSender -- chacune avec son propre Lambda d'erreur dédié et son
    // propre état d'échec final, plutôt qu'une gestion d'erreur partagée.
    // Détail business confirmé : une FinancialStepException (erreur
    // métier) n'est jamais retentée (MaxAttempts: 0), contrairement aux
    // erreurs Lambda transitoires (6 tentatives) ou autres (4 tentatives).
    private static ArchDiagram BuildFinancialValidation() => new()
    {
        Key = "financial_validation",
        Title = "Financial — Validation (ingestion AWS)",
        W = 1400,
        H = 480,
        Nodes = new List<ArchNode>
        {
            new() { Id = "fv_s3", X = 20, Y = 180, W = 180, H = 90, Cat = ArchCategory.Source, Label = "S3 financialdomain\nValidation" },
            new() { Id = "fv_validator", X = 260, Y = 180, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nValidationValidator" },
            new() { Id = "fv_integration", X = 520, Y = 180, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nValidationIntegrationOperation" },
            new() { Id = "fv_eventsender", X = 800, Y = 180, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nValidationEventSender" },
            new() { Id = "fv_webhook", X = 1060, Y = 180, W = 200, H = 90, Cat = ArchCategory.Hub, Label = "WebHook", Detail = "kubapay", DetailSelect = "kp_webhook" },
            new() { Id = "fv_err_validator", X = 260, Y = 340, W = 200, H = 90, Cat = ArchCategory.Fraud, Label = "Erreur\n(ValidatorError → Fail)" },
            new() { Id = "fv_err_integration", X = 520, Y = 340, W = 220, H = 90, Cat = ArchCategory.Fraud, Label = "Erreur\n(IntegrationOperationError → Fail)" },
            new() { Id = "fv_err_eventsender", X = 800, Y = 340, W = 200, H = 90, Cat = ArchCategory.Fraud, Label = "Erreur\n(EventSenderError → Fail)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "fv_s3", To = "fv_validator", Points = Pts((200,225),(260,225)) },
            new() { From = "fv_validator", To = "fv_integration", Points = Pts((460,225),(520,225)) },
            new() { From = "fv_integration", To = "fv_eventsender", Points = Pts((740,225),(800,225)) },
            new() { From = "fv_eventsender", To = "fv_webhook", Points = Pts((1000,225),(1060,225)), Label = "validation.received", LabelX = 1030, LabelY = 160, PinLabel = true },
            new() { From = "fv_validator", To = "fv_err_validator", Points = Pts((360,270),(360,340)), Label = "échec (retries épuisés)", LabelX = 360, LabelY = 305, PinLabel = true },
            new() { From = "fv_integration", To = "fv_err_integration", Points = Pts((630,270),(630,340)), Label = "échec (retries épuisés)", LabelX = 630, LabelY = 305, PinLabel = true },
            new() { From = "fv_eventsender", To = "fv_err_eventsender", Points = Pts((900,270),(900,340)), Label = "échec (retries épuisés)", LabelX = 900, LabelY = 305, PinLabel = true }
        }
    };

    // Confirmé par une troisième state machine Step Functions fournie par
    // l'utilisateur (domaine Financial, type "order") : chaîne identique à
    // Validation ci-dessus (même nommage Validator/IntegrationOperation/
    // EventSender, même règle FinancialStepException non retentée), mais
    // indépendante -- deux state machines séparées, pas une seule
    // paramétrée par type.
    private static ArchDiagram BuildFinancialOrder() => new()
    {
        Key = "financial_order",
        Title = "Financial — Order (ingestion AWS)",
        W = 1400,
        H = 480,
        Nodes = new List<ArchNode>
        {
            new() { Id = "fo_s3", X = 20, Y = 180, W = 180, H = 90, Cat = ArchCategory.Source, Label = "S3 financialdomain\nOrder" },
            new() { Id = "fo_validator", X = 260, Y = 180, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nOrderValidator" },
            new() { Id = "fo_integration", X = 520, Y = 180, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nOrderIntegrationOperation" },
            new() { Id = "fo_eventsender", X = 800, Y = 180, W = 200, H = 90, Cat = ArchCategory.Pipeline, Label = "Lambda\nOrderEventSender" },
            new() { Id = "fo_webhook", X = 1060, Y = 180, W = 200, H = 90, Cat = ArchCategory.Hub, Label = "WebHook", Detail = "kubapay", DetailSelect = "kp_webhook" },
            new() { Id = "fo_err_validator", X = 260, Y = 340, W = 200, H = 90, Cat = ArchCategory.Fraud, Label = "Erreur\n(ValidatorError → Fail)" },
            new() { Id = "fo_err_integration", X = 520, Y = 340, W = 220, H = 90, Cat = ArchCategory.Fraud, Label = "Erreur\n(IntegrationOperationError → Fail)" },
            new() { Id = "fo_err_eventsender", X = 800, Y = 340, W = 200, H = 90, Cat = ArchCategory.Fraud, Label = "Erreur\n(EventSenderError → Fail)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "fo_s3", To = "fo_validator", Points = Pts((200,225),(260,225)) },
            new() { From = "fo_validator", To = "fo_integration", Points = Pts((460,225),(520,225)) },
            new() { From = "fo_integration", To = "fo_eventsender", Points = Pts((740,225),(800,225)) },
            new() { From = "fo_eventsender", To = "fo_webhook", Points = Pts((1000,225),(1060,225)), Label = "order.received", LabelX = 1030, LabelY = 160, PinLabel = true },
            new() { From = "fo_validator", To = "fo_err_validator", Points = Pts((360,270),(360,340)), Label = "échec (retries épuisés)", LabelX = 360, LabelY = 305, PinLabel = true },
            new() { From = "fo_integration", To = "fo_err_integration", Points = Pts((630,270),(630,340)), Label = "échec (retries épuisés)", LabelX = 630, LabelY = 305, PinLabel = true },
            new() { From = "fo_eventsender", To = "fo_err_eventsender", Points = Pts((900,270),(900,340)), Label = "échec (retries épuisés)", LabelX = 900, LabelY = 305, PinLabel = true }
        }
    };

    // Tap EMV (Open Payment / cEMV) : un type de flux à part, distinct des
    // UD classiques. Le tap part directement de l'équipement vers
    // LittlePay (partenaire externe, paiement + tokenisation), qui notifie
    // Kuba par webhook ("transaction_received", signé HMAC) au KSI (Kuba
    // SMO Interface -- deux tâches ECS, KSI-in et KSI-out, chacune avec sa
    // propre file SQS et, côté entrée, son API Gateway filtrée pour
    // n'accepter que LittlePay). Les services eO (historiquement
    // on-premise) enrichissent/valident le tap, construisent le voyage et
    // calculent le tarif, puis KSI-out renvoie le tap valorisé à
    // LittlePay pour le débit réel -- qui transite ensuite par eZyness
    // (La Banque Postale), comme les paiements CB côté CCH. En parallèle,
    // comme Nexum, eO envoie aussi sa propre UD vers UD Manager par le
    // même point d'entrée privé.
    private static ArchDiagram BuildEo() => new()
    {
        Key = "eo",
        Title = "Tap EMV (eO / LittlePay) — détail",
        W = 1680,
        H = 560,
        Nodes = new List<ArchNode>
        {
            new() { Id = "eo_embarque", X = 20, Y = 120, W = 170, H = 90, Cat = ArchCategory.Source, Label = "Équipement\nEMV (eO)" },
            new() { Id = "eo_littlepay", X = 260, Y = 120, W = 170, H = 90, Cat = ArchCategory.Partner, Label = "LittlePay" },
            new() { Id = "eo_ksi_in", X = 500, Y = 120, W = 170, H = 90, Cat = ArchCategory.Integration, Label = "KSI — in\n(ECS)" },
            new() { Id = "eo_sqs_in", X = 740, Y = 120, W = 150, H = 90, Cat = ArchCategory.Integration, Label = "SQS entrée" },
            new() { Id = "eo_core", X = 960, Y = 90, W = 220, H = 150, Cat = ArchCategory.Hub, Label = "eO\n(enrichissement, voyage, tarif)", Detail = "eo_internal" },
            new() { Id = "eo_sqs_out", X = 1250, Y = 120, W = 150, H = 90, Cat = ArchCategory.Integration, Label = "SQS sortie" },
            new() { Id = "eo_ksi_out", X = 1470, Y = 120, W = 170, H = 90, Cat = ArchCategory.Integration, Label = "KSI — out\n(ECS)" },
            new() { Id = "eo_error", X = 485, Y = 320, W = 200, H = 90, Cat = ArchCategory.Fraud, Label = "SQS erreur" },
            new() { Id = "eo_udm", X = 960, Y = 320, W = 220, H = 90, Cat = ArchCategory.Hub, Label = "UD Manager" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "eo_embarque", To = "eo_littlepay", Points = Pts((190,165),(260,165)), Label = "tap EMV (carte bancaire sans contact)", LabelX = 225, LabelY = 80 },
            new() { From = "eo_littlepay", To = "eo_ksi_in", Points = Pts((430,165),(500,165)), Label = "webhook transaction_received (HMAC)", LabelX = 465, LabelY = 80 },
            new() { From = "eo_ksi_in", To = "eo_sqs_in", Points = Pts((670,165),(740,165)) },
            new() { From = "eo_ksi_in", To = "eo_error", Points = Pts((585,210),(585,320)), Label = "signature invalide", LabelX = 600, LabelY = 255 },
            new() { From = "eo_sqs_in", To = "eo_core", Points = Pts((890,165),(960,165)), Label = "QueueService", LabelX = 925, LabelY = 80 },
            new() { From = "eo_core", To = "eo_sqs_out", Points = Pts((1180,165),(1250,165)), Label = "QueueServiceOut", LabelX = 1215, LabelY = 80 },
            new() { From = "eo_sqs_out", To = "eo_ksi_out", Points = Pts((1400,165),(1470,165)) },
            new() { From = "eo_core", To = "eo_udm", Points = Pts((1070,240),(1070,320)), Label = "UD validation (DataIntegrationPrivate-API)", LabelX = 1070, LabelY = 275 },
            new() { From = "eo_ksi_out", To = "eo_littlepay", Points = Pts((1555,210),(1555,480),(345,480),(345,210)), Label = "tap valorisé (tarif calculé)", LabelX = 950, LabelY = 455 }
        }
    };

    // Intérieur du nœud "eO" (hub) de BuildEo() ci-dessus : deux services
    // Windows distincts (tous deux sur le serveur applicatif EOTASKS) --
    // Enrich & Validate (ER), qui valide/enrichit le tap, et Journey
    // Construction (JC), qui l'apparie à un voyage (TapMatching) et gère
    // le délai d'attente d'un tap de clôture (LateTap, 4h par défaut,
    // paramétrable via tr_setting_value). Les deux s'appuient sur la même
    // base SQL Server "Authority" (serveur emdb1) ; un échec d'enrichissement
    // repart vers une file RabbitMQ de récupération plutôt que vers la SQS
    // d'erreur du KSI (celle-ci ne couvre que l'entrée). Le calcul tarifaire,
    // une fois le voyage complet, lit la grille Origine/Destination dans
    // ebriodb (base brio partagée, pas Authority) avant de renvoyer le tap
    // valorisé vers la file de sortie. Sourcé depuis Confluence ("What is
    // eO?", le manuel d'utilisation eO, et la liste des tables de la base
    // EMV), pas reconstruit de mémoire.
    private static ArchDiagram BuildEoInternal() => new()
    {
        Key = "eo_internal",
        Title = "eO — architecture interne",
        W = 1400,
        H = 500,
        Nodes = new List<ArchNode>
        {
            new() { Id = "eoi_queuein", X = 20, Y = 150, W = 190, H = 90, Cat = ArchCategory.Integration, Label = "QueueService In\n(Windows, EOTASKS)" },
            new() { Id = "eoi_er", X = 280, Y = 150, W = 210, H = 90, Cat = ArchCategory.Hub, Label = "Enrich & Validate (ER)\n(Windows, EOTASKS)" },
            new() { Id = "eoi_jc", X = 560, Y = 150, W = 220, H = 90, Cat = ArchCategory.Hub, Label = "Journey Construction (JC)\n(Windows, EOTASKS)" },
            new() { Id = "eoi_fare", X = 850, Y = 150, W = 220, H = 90, Cat = ArchCategory.Pipeline, Label = "Calcul tarifaire\n(voyage complet)" },
            new() { Id = "eoi_queueout", X = 1140, Y = 150, W = 190, H = 90, Cat = ArchCategory.Integration, Label = "QueueService Out\n(Windows, EOTASKS)" },
            new() { Id = "eoi_rabbitmq", X = 280, Y = 340, W = 210, H = 90, Cat = ArchCategory.Fraud, Label = "RabbitMQ\n(file de récupération)" },
            new() { Id = "eoi_authority", X = 560, Y = 340, W = 220, H = 90, Cat = ArchCategory.Report, Label = "Authority (SQL Server)\nTap, tr_setting_value" },
            new() { Id = "eoi_ebriodb", X = 850, Y = 340, W = 220, H = 90, Cat = ArchCategory.Report, Label = "ebriodb\ngrille Origine/Destination" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "eoi_queuein", To = "eoi_er", Points = Pts((210,195),(280,195)), Label = "TokenizedTap", LabelX = 245, LabelY = 110 },
            new() { From = "eoi_er", To = "eoi_jc", Points = Pts((490,195),(560,195)), Label = "tap validé", LabelX = 525, LabelY = 110 },
            new() { From = "eoi_er", To = "eoi_rabbitmq", Points = Pts((385,240),(385,340)), Label = "échec (retries épuisés)", LabelX = 400, LabelY = 285 },
            new() { From = "eoi_er", To = "eoi_authority", Points = Pts((420,240),(420,290),(670,290),(670,340)), Label = "config tr_setting_value, Tap", LabelX = 545, LabelY = 275 },
            new() { From = "eoi_jc", To = "eoi_authority", Points = Pts((670,240),(670,340)), Label = "voyage, LateTap (4h)", LabelX = 690, LabelY = 285 },
            new() { From = "eoi_jc", To = "eoi_fare", Points = Pts((780,195),(850,195)), Label = "voyage complet", LabelX = 815, LabelY = 110 },
            new() { From = "eoi_fare", To = "eoi_ebriodb", Points = Pts((960,240),(960,340)), Label = "grille O/D", LabelX = 980, LabelY = 285 },
            new() { From = "eoi_fare", To = "eoi_queueout", Points = Pts((1070,195),(1140,195)), Label = "tap valorisé", LabelX = 1105, LabelY = 110 }
        }
    };

    // DAT (distributeur automatique de titres) : un exemple parmi les
    // terminaux, pris pour détailler ce à quoi ressemble l'intérieur d'un
    // équipement -- PAX, EMB, TPV et eO n'ont pas (encore) leur propre vue
    // détaillée. Trois services Windows locaux, lancés dans l'ordre par un
    // script de démarrage Sigma (Settings.Api, puis Device.Api, puis
    // Front) ; Front affiche en plein écran (Chromium) une webapp Angular
    // hébergée dans le cloud, qui appelle ensuite les API Sale/Device
    // standard de Kuba comme n'importe quel autre équipement.
    private static ArchDiagram BuildDat() => new()
    {
        Key = "dat",
        Title = "DAT — architecture interne",
        W = 1080,
        H = 620,
        Nodes = new List<ArchNode>
        {
            new() { Id = "dat_s3_config", X = 20, Y = 140, W = 190, H = 90, Cat = ArchCategory.Integration, Label = "S3\ndevices-project-config" },
            new() { Id = "dat_settings_api", X = 270, Y = 140, W = 230, H = 90, Cat = ArchCategory.Integration, Label = "Kuba.Tvm.Settings.Api\n(local)" },
            new() { Id = "dat_front", X = 560, Y = 110, W = 220, H = 150, Cat = ArchCategory.Hub, Label = "Kuba.Tvm.Front\n(Chromium + webapp Angular)" },
            new() { Id = "dat_sale_api", X = 840, Y = 140, W = 200, H = 90, Cat = ArchCategory.Hub, Label = "Kuba API Sale\n(CreateOrder)", Detail = "dat_distribution" },
            new() { Id = "dat_device_api", X = 560, Y = 340, W = 220, H = 90, Cat = ArchCategory.Integration, Label = "Kuba.Tvm.Device.Api\n(local)" },
            new() { Id = "dat_peripherals", X = 560, Y = 480, W = 240, H = 100, Cat = ArchCategory.Source, Label = "Périphériques\n(SDK Sigma + lecteur direct)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "dat_s3_config", To = "dat_settings_api", Points = Pts((210,185),(270,185)) },
            new() { From = "dat_settings_api", To = "dat_front", Points = Pts((500,185),(560,185)), Label = "config locale (install, multi-tenant)", LabelX = 530, LabelY = 100 },
            new() { From = "dat_front", To = "dat_sale_api", Points = Pts((780,165),(840,165)), Label = "CreateOrder (vente ABT)", LabelX = 810, LabelY = 100 },
            new() { From = "dat_sale_api", To = "dat_front", Points = Pts((840,215),(780,215)), Label = "ticket (contenu logique)", LabelX = 910, LabelY = 270 },
            new() { From = "dat_front", To = "dat_device_api", Points = Pts((670,260),(670,340)), Label = "affichage, impression", LabelX = 740, LabelY = 300 },
            new() { From = "dat_device_api", To = "dat_peripherals", Points = Pts((670,430),(670,480)) },
            new() { From = "dat_peripherals", To = "dat_front", Points = Pts((560,530),(530,530),(530,235),(560,235)), Label = "événements (SignalR) : tap, retrait carte…", LabelX = 350, LabelY = 500, PinLabel = true }
        }
    };

    // DAT card distribution (écriture de carte Calypso), sourced from a TVM
    // Software sequence diagram the user shared (Stoplight) -- confirmed by
    // the user as the up-to-date behavior, superseding the earlier "pas
    // encore d'écriture de carte" note on dat_device_api (now corrected
    // there too). "TVM" matches the existing Kuba.Tvm.* components (Front,
    // Device.Api) already in BuildDat(). The sale cycle itself (CreateOrder)
    // reuses the same API Sale as other channels, but under a different
    // endpoint naming here (CreateOrder(CheckoutId) vs POST
    // Checkouts/Orders) -- not asserted to be identical, so left as its own
    // node rather than cross-linked to api_sales_internal.
    private static ArchDiagram BuildDatDistribution() => new()
    {
        Key = "dat_distribution",
        Title = "DAT — distribution (écriture de carte)",
        W = 1660,
        H = 620,
        Nodes = new List<ArchNode>
        {
            new() { Id = "dd_card", X = 20, Y = 150, W = 200, H = 100, Cat = ArchCategory.Source, Label = "Carte présentée\n(lecture média sans contact)" },
            new() { Id = "dd_context", X = 260, Y = 150, W = 220, H = 100, Cat = ArchCategory.Pipeline, Label = "CreateContext(MediaContent)\n→ ContextId" },
            new() { Id = "dd_salecycle", X = 520, Y = 150, W = 220, H = 100, Cat = ArchCategory.Hub, Label = "Cycle de vente habituel\n(API Sale, CreateOrder) → OrderId" },
            new() { Id = "dd_getdistributions", X = 780, Y = 150, W = 260, H = 100, Cat = ArchCategory.Integration, Label = "GetDistributionsForOrder(OrderId)\n→ liste de DistributionId" },
            new() { Id = "dd_media", X = 780, Y = 320, W = 260, H = 90, Cat = ArchCategory.Pipeline, Label = "Distribution type Media\nProcessDistribution → OK" },
            new() { Id = "dd_transport_get", X = 1080, Y = 320, W = 260, H = 90, Cat = ArchCategory.Pipeline, Label = "Distribution type TransportProduct\nGetDistribution → DistributionInfo" },
            new() { Id = "dd_write", X = 1080, Y = 470, W = 260, H = 100, Cat = ArchCategory.Hub, Label = "Écriture de la carte\n(Distribute, Write card, calcul du résultat)" },
            new() { Id = "dd_ack", X = 1380, Y = 470, W = 240, H = 100, Cat = ArchCategory.Pipeline, Label = "AcknowledgeDistributions\n(DistributionResult) → OK" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "dd_card", To = "dd_context", Points = Pts((220,200),(260,200)) },
            new() { From = "dd_context", To = "dd_salecycle", Points = Pts((480,200),(520,200)) },
            new() { From = "dd_salecycle", To = "dd_getdistributions", Points = Pts((740,200),(780,200)) },
            new() { From = "dd_getdistributions", To = "dd_media", Points = Pts((850,250),(850,320)), Label = "type Media", LabelX = 850, LabelY = 270, PinLabel = true },
            new() { From = "dd_getdistributions", To = "dd_transport_get", Points = Pts((970,250),(970,285),(1210,285),(1210,320)), Label = "type TransportProduct", LabelX = 1210, LabelY = 270, PinLabel = true },
            new() { From = "dd_transport_get", To = "dd_write", Points = Pts((1210,410),(1210,470)) },
            new() { From = "dd_write", To = "dd_ack", Points = Pts((1340,520),(1380,520)) }
        }
    };

    // The majority path in KP1.2 (see the general view's own edge labels):
    // Kinesis Firehose converts each UD type's stream to Parquet on S3;
    // AWS Glue jobs ("parquet2redshift_domain" / "_order_domain") load it
    // into Redshift daily (J+1), alongside the CGM visualization rights
    // from T_SOCIETE_VISU; QuickSight then reads the result. CCH has its
    // own full detail view (its own AWS account for Aurora/Glue/Redshift/
    // QuickSight) -- not repeated here. KubaView, below, shares this same
    // physical Redshift cluster (a separate database, not a separate
    // cluster) but is otherwise a fully independent pipeline: Zero-ETL
    // instead of Firehose/Glue, no standard dashboard catalog, each report
    // built to order. Sourced from Confluence pages on QuickSight's
    // architecture, the Glue reintegration runbooks, and the reporting
    // cluster's own database/schema inventory, not reconstructed from
    // memory.
    private static ArchDiagram BuildAnalytic() => new()
    {
        Key = "analytic",
        Title = "Analytic — détail AWS",
        W = 1500,
        H = 360,
        Nodes = new List<ArchNode>
        {
            new() { Id = "an_firehose", X = 20, Y = 110, W = 220, H = 100, Cat = ArchCategory.Integration, Label = "Kinesis Firehose\n(un flux par type d'UD)" },
            new() { Id = "an_s3", X = 280, Y = 110, W = 200, H = 100, Cat = ArchCategory.Integration, Label = "S3\nfichiers Parquet (par tenant)" },
            new() { Id = "an_cgm", X = 520, Y = 10, W = 240, H = 70, Cat = ArchCategory.Report, Label = "T_SOCIETE_VISU\n→ cloisonnement CGM" },
            new() { Id = "an_glue", X = 520, Y = 110, W = 240, H = 100, Cat = ArchCategory.Integration, Label = "AWS Glue\nparquet2redshift_domain / _order_domain" },
            new() { Id = "an_redshift", X = 800, Y = 110, W = 260, H = 100, Cat = ArchCategory.Report, Label = "Redshift <env>-redshift-reporting\nschéma analytics" },
            new() { Id = "an_quicksight", X = 1100, Y = 110, W = 240, H = 100, Cat = ArchCategory.Report, Label = "QuickSight\n(catalogue de tableaux de bord)" },
            new() { Id = "an_kubaview_etl", X = 520, Y = 250, W = 240, H = 70, Cat = ArchCategory.Integration, Label = "Intégration Zero-ETL\n(KubaView.ETL)" },
            new() { Id = "an_kubaview_redshift", X = 800, Y = 250, W = 260, H = 70, Cat = ArchCategory.Report, Label = "Redshift <env>-redshift-reporting\nbase kubaview" },
            new() { Id = "an_kubaview_quicksight", X = 1100, Y = 250, W = 240, H = 70, Cat = ArchCategory.Report, Label = "QuickSight\nKubaView (rapports sur mesure)" }
        },
        Edges = new List<ArchEdge>
        {
            new() { From = "an_firehose", To = "an_s3", Points = Pts((240,160),(280,160)) },
            new() { From = "an_s3", To = "an_glue", Points = Pts((480,160),(520,160)) },
            new() { From = "an_cgm", To = "an_glue", Points = Pts((640,80),(640,110)) },
            new() { From = "an_glue", To = "an_redshift", Points = Pts((760,160),(800,160)), Label = "J+1", LabelX = 780, LabelY = 180 },
            new() { From = "an_redshift", To = "an_quicksight", Points = Pts((1060,160),(1100,160)) },
            new() { From = "an_kubaview_etl", To = "an_kubaview_redshift", Points = Pts((760,285),(800,285)), Dashed = true, Label = "0-ETL", LabelX = 780, LabelY = 305 },
            new() { From = "an_kubaview_redshift", To = "an_kubaview_quicksight", Points = Pts((1060,285),(1100,285)) }
        }
    };

    public static readonly IReadOnlyDictionary<string, ArchDiagram> Views = new Dictionary<string, ArchDiagram>
    {
        ["general"] = BuildGeneral(),
        ["cityway"] = BuildCityway(),
        ["api_sales_internal"] = BuildApiSalesInternal(),
        ["vpc_cycle"] = BuildVpcCycle(),
        ["udm"] = BuildUdm(),
        ["udm_ecs_internal"] = BuildUdmEcsInternal(),
        ["nexum"] = BuildNexum(),
        ["sil"] = BuildSil(),
        ["kubapay"] = BuildKubapay(),
        ["kubapay_export"] = BuildKubapayExport(),
        ["openpayment_emv"] = BuildOpenpaymentEmv(),
        ["sdh_sales_osdm"] = BuildSdhSalesOsdm(),
        ["sdh_sales_v3"] = BuildSdhSalesV3(),
        ["sdh_booking_lifecycle"] = BuildSdhBookingLifecycle(),
        ["sdh_refund_flow"] = BuildSdhRefundFlow(),
        ["fine_settlement"] = BuildFineSettlement(),
        ["titan_files"] = BuildTitanFiles(),
        ["sepa_direct_debit"] = BuildSepaDirectDebit(),
        ["mticket_purchase"] = BuildMticketPurchase(),
        ["analytic"] = BuildAnalytic(),
        ["cch"] = BuildCch(),
        ["wsvente"] = BuildWsVente(),
        ["gds"] = BuildGds(),
        ["wscustomer"] = BuildWsCustomer(),
        ["wsmedia"] = BuildWsMedia(),
        ["wsauth"] = BuildWsAuth(),
        ["wspublicapi"] = BuildWsPublicApi(),
        ["wsqrv"] = BuildWsQrv(),
        ["prepare"] = BuildPrepare(),
        ["pdc"] = BuildPdc(),
        ["fraud_inspection"] = BuildFraudInspection(),
        ["financial_validation"] = BuildFinancialValidation(),
        ["financial_order"] = BuildFinancialOrder(),
        ["eo"] = BuildEo(),
        ["eo_internal"] = BuildEoInternal(),
        ["dat"] = BuildDat(),
        ["dat_distribution"] = BuildDatDistribution()
    };

    public static readonly IReadOnlyDictionary<string, ArchDescription> Descriptions = new Dictionary<string, ArchDescription>
    {
        ["terminaux"] = new() { Cat = ArchCategory.Source, Title = "Terminaux", DetailOptions = TerminauxDetailOptions, Text = "PAX (PDC, TPVS, PDVV), EMB (pupitres et valideurs), TPV, eO : les équipements à bord ou en guichet qui génèrent les ventes, validations et contrôles — les « UD » (unités de données). Chaque UD part en JSON vers UD Manager, via l'API Sales (voir ci-contre). En sens inverse, les terminaux reçoivent leur propre paramétrage : certains (DAT) le récupèrent directement sur un bucket S3 dédié (devices-project-config), en cache local rafraîchi périodiquement (24h par défaut, ou à la demande via un fichier de commande déposé sur ce même bucket) ; l'import GTFS central fait aussi correspondre chaque course à sa « référence SAE » (via le TripId), pour que les équipements embarqués recoupent le SAE du véhicule avec la topologie Kuba. Cas à part : le tap EMV (carte bancaire sans contact, Open Payment) sur un équipement eO ne part pas directement vers UD Manager, mais vers LittlePay puis le KSI. Clic droit sur la carte (ou les boutons ci-contre) pour choisir la vue détaillée : DAT (architecture interne, prise comme exemple), TPV (chemin legacy WS Vente / SDD, pour les TPV antérieurs à KP1.2 2303), EMV (tap EMV sur eO / LittlePay), PDC (Portable de Contrôle : statistiques de contrôle vers Fraud, et PV bruts vers Titan, deux chemins indépendants). PAX et EMB n'ont pas (encore) leur propre vue détaillée. Les webservices legacy eux-mêmes (GDS, Customer...) ont leur propre nœud WebServices, ci-contre." },
        ["api_sales"] = new() { Cat = ArchCategory.Integration, Title = "API Sales", Detail = "api_sales_internal", Text = "Point d'entrée réel des ventes modernes (PAX, EMB, TPV depuis KP1.2 2303, DAT, eBoutique...) : création du panier, ajout des produits, validation du panier (checkout), paiement, puis commande -- plusieurs appels successifs qui partagent un contexte (id du panier, etc). C'est elle qui crée le contrat, et non l'API Contract elle-même (voir le domaine Contract dans le détail KubaPay). Gère aussi l'après-vente : remboursement partiel ou total (avec ou sans frais selon la flexibilité du produit), libération sans frais pendant le délai de rétractation, annulation de titres déjà émis, et échange contre un autre produit." },
        ["as_panier"] = new() { Cat = ArchCategory.Pipeline, Title = "Création du panier", Text = "Première étape de la vente via API Sales (POST Carts), commune à tous les canaux modernes (PAX, EMB, TPV depuis KP1.2 2303, DAT, eBoutique...). Les appels suivants partagent son contexte (id du panier, etc)." },
        ["as_produits"] = new() { Cat = ArchCategory.Pipeline, Title = "Ajout des produits", Text = "Ajoute les produits au panier créé à l'étape précédente, dans le même contexte (id du panier) : GET Products (cart-id, media-id, sellable=true) pour lister les produits proposés, puis POST Carts/Items (product-id, quantité) pour chacun -- en boucle tant que des produits restent à ajouter." },
        ["as_checkout"] = new() { Cat = ArchCategory.Pipeline, Title = "Checkout", Text = "Une fois le panier complet, sa validation (POST Cart/Checkouts) crée un Checkout et calcule le montant à payer -- étape intermédiaire entre l'ajout des produits et le paiement proprement dit." },
        ["as_paiement"] = new() { Cat = ArchCategory.Pipeline, Title = "Paiement", DetailOptions = new List<ArchDetailOption> { new() { Label = "Produit PostPaiement", Detail = "sepa_direct_debit" } }, Text = "Paiement du checkout (POST Checkouts/Payments), une fois son montant connu, avant la commande proprement dite. Pour un produit postpayé, ce paiement est un prélèvement SEPA -- voir le détail." },
        ["as_commande"] = new() { Cat = ArchCategory.Hub, Title = "Commande", Detail = "kubapay", DetailSelect = "kp_contract", Text = "Dernière étape de la vente : la commande (POST Checkouts/Orders). C'est elle qui crée le contrat -- pas l'API Contract elle-même (voir le détail KubaPay, domaine Contract)." },
        ["as_remboursement"] = new() { Cat = ArchCategory.Pipeline, Title = "Remboursement", Text = "Après-vente : remboursement partiel ou total, avec ou sans frais selon la flexibilité du produit." },
        ["as_liberation"] = new() { Cat = ArchCategory.Pipeline, Title = "Libération", Text = "Après-vente : libération sans frais, pendant le délai de rétractation." },
        ["as_annulation"] = new() { Cat = ArchCategory.Pipeline, Title = "Annulation", Text = "Après-vente : annulation de titres déjà émis." },
        ["as_echange"] = new() { Cat = ArchCategory.Pipeline, Title = "Échange", Text = "Après-vente : échange contre un autre produit." },
        ["wsvente"] = new() { Cat = ArchCategory.Source, Title = "WebServices (legacy)", DetailOptions = WebServiceDetailOptions, Text = "Famille de webservices et exécutables legacy, héritée du socle d'origine (VIX/eBrio, pré-Kuba), colocalisée en IIS sur les serveurs on-premise COM et APP : WS Vente (vente elle-même, jusqu'à KP1.2 2303, serveur COM) et son compagnon SDD (un exécutable, pas un webservice, sur le Serveur FLOW), GDS (gestion des stocks, serveur APP), WS Customer (recherche et fiche client, serveur COM), WS Media (porteur, attribution, création de carte, serveur COM), WS GA (authentification, « Gestion des Accès », serveur COM), PublicAPI (façade REST/OAuth2 vers plusieurs de ces mêmes webservices, serveur COM) et WS QRV (billets 1 voyage QR pour la vente mobile, serveur COM) -- au moins. Le moteur de vente (WSSales) appelle d'ailleurs directement la plupart de ces webservices (Customer, Media, Fraud, GDS, DirectDebit...) lors d'une vente, en plus des TPV qui les appellent via l'API Gateway. Seul WS Vente alimente UD Manager (voir ci-contre, « Flux legacy ») ; les autres sont des services CRUD indépendants, appelés directement par les TPV via l'API Gateway. Clic droit sur la carte (ou les boutons ci-contre) pour choisir la vue détaillée." },
        ["wv_wsvente"] = new() { Cat = ArchCategory.Pipeline, Title = "WS Vente", Text = "Webservice legacy (VIX_Sale) hébergé en IIS sur le serveur on-premise COM -- distinct de SDD, un exécutable qui tourne sur le Serveur FLOW. Reçoit du TPV la vente elle-même (jusqu'à KP1.2 2303) et la transmet à Prepare+ au format XML ; une option (NewUdManager) permet aussi un envoi direct à UD Manager au format JSON, sans passer par Prepare+. Colocalisé sur la même instance IIS que WS Customer, WS Media et un service d'authentification (famille VIX, héritage du socle d'origine, pré-Kuba)." },
        ["wv_tpv"] = new() { Cat = ArchCategory.Source, Title = "TPV", Detail = "vpc_cycle", Text = "Terminal Point de Vente (legacy, routier). Envoie la vente elle-même (jusqu'à KP1.2 2303) par webservice à WS Vente (serveur COM). Envoie séparément à SDD (exécutable sur le Serveur FLOW, via SyncBackPro, relais SFTP SFTPGo) ses accusés de réception, l'image carte et les alarmes ; reçoit en retour la gamme tarifaire, le paramétrage et les VPC en attente. Peut aussi initier une VPC (vente par correspondance) : rechargement à distance d'un contrat, sans présence de la carte, exécuté ensuite par les équipements embarqués ou le TPV lui-même -- voir le détail pour le cycle complet de la VPC." },
        ["wv_sdd"] = new() { Cat = ArchCategory.Pipeline, Title = "SDD", Text = "Exécutable (pas un webservice) tournant sur le Serveur FLOW -- distinct du serveur COM qui porte WS Vente. Transforme les flux sortant du TPV (accusés, image carte, alarmes) en fichiers XML, lus par Prepare+ pour être transformés, bulkés et intégrés. Pousse aussi vers le TPV, par SyncBackPro/SFTP, la gamme tarifaire, le paramétrage et un envoi quotidien distinct des fichiers VPC en attente. Les accusés de réception (carte, liste noire, VPC) suivent ce même chemin -- confirmé par la spécification VPC : ils rejoignent eux aussi Prepare+ (voir ci-contre). Gérait aussi, jusqu'à KP1.2 2303, la création des dossiers de prélèvement ; leur suivi des impayés reste aujourd'hui sur un service dédié, hors de ce schéma." },
        ["wv_prepare"] = new() { Cat = ArchCategory.Pipeline, Title = "Prepare+", Detail = "prepare", DetailSelect = "pp_prepare", Text = "Lit les fichiers XML déposés par WS Vente (la vente elle-même, jusqu'à KP1.2 2303) et par SDD (accusés, image carte, alarmes), pour les transformer, bulker et intégrer. Composant on-premise, pas AWS. Deuxième rôle, hors de cette chaîne : les statistiques de contrôle (PV, infractions) remontent depuis le PDC vers UD Manager en tant qu'« UD Control », distincte de l'« UD vente ». Troisième rôle : l'intégration des comptes-rendus de VPC -- Prepare en extrait les stats, génère un CSV, qu'un composant dédié range selon son statut (traité/erreur) avant de le reverser vers SDD/SBI pour mettre à jour le statut de la VPC. Reçoit aussi, confirmé par le schéma de référence, des fichiers directement des équipements embarqués (EMB) -- voir le détail pour les deux dossiers d'entrée et les deux chemins de sortie." },
        ["wv_udmanager"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Text = "Jusqu'à KP1.2 2303, recevait ici la vente TPV issue de ce chemin legacy (« UD vente »), soit via Prepare+ (XML), soit directement depuis WS Vente (JSON, option NewUdManager). Depuis, la vente TPV part directement par l'API Gateway, comme PAX/EMB. Reçoit en plus, toujours via Prepare+, les statistiques de contrôle du PDC sous forme d'« UD Control »." },
        ["wv_tpvs"] = new() { Cat = ArchCategory.Source, Title = "TPVS", Text = "TPVS (PAX), comme PDC et EMB : envoie ses UD directement à Prepare+, sans passer par SDD ni par WS Vente." },
        ["wv_pdc"] = new() { Cat = ArchCategory.Source, Title = "PDC (contrôle)", Text = "Portable de Contrôle (PAX en mode contrôle). Ses statistiques de contrôle (PV, infractions) remontent vers Prepare+, qui les transmet à UD Manager -- chemin distinct de l'export des PV bruts vers Titan (voir le détail PDC, qui réunit les deux). Comme TPVS et EMB, ce chemin vers Prepare+ est direct, sans passer par SDD." },
        ["wv_emb"] = new() { Cat = ArchCategory.Source, Title = "EMB (pupitres, valideurs)", Text = "Pupitres et valideurs embarqués. Comme PDC et TPVS, envoient leurs UD directement à Prepare+, sans passer par SDD ni par WS Vente -- confirmé aussi par le détail Prepare+ (dossier DATA_IN\\EMB)." },
        ["vpc_tpv"] = new() { Cat = ArchCategory.Source, Title = "TPV", Text = "Peut initier une VPC (vente par correspondance) : rechargement à distance d'un contrat, sans présence de la carte. Reçoit aussi de SDD, chaque jour, la liste des VPC en attente d'exécution." },
        ["vpc_exec"] = new() { Cat = ArchCategory.Pipeline, Title = "Exécution de la VPC", Text = "Le rechargement à distance est exécuté soit par les équipements embarqués, soit par le TPV lui-même." },
        ["vpc_sdd"] = new() { Cat = ArchCategory.Pipeline, Title = "SDD", Text = "Relais SyncBackPro/SFTP : pousse quotidiennement vers le TPV les fichiers VPC en attente, et fait remonter les accusés de réception VPC vers Prepare+ -- le même chemin que les accusés carte et liste noire." },
        ["vpc_prepare"] = new() { Cat = ArchCategory.Hub, Title = "Prepare+", Detail = "prepare", DetailSelect = "pp_prepare", Text = "Extrait les statistiques des comptes-rendus de VPC reçus, et génère un fichier CSV -- voir le détail Prepare+ pour ses autres rôles (vente TPV, UD Control du PDC)." },
        ["vpc_csv"] = new() { Cat = ArchCategory.Pipeline, Title = "CSV (statut par VPC)", Text = "Contient le statut de chaque VPC extrait des comptes-rendus, en attente de tri." },
        ["vpc_tri"] = new() { Cat = ArchCategory.Pipeline, Title = "Tri par statut", Text = "Un composant dédié range le CSV selon le statut de chaque VPC (traité ou en erreur), avant de le reverser vers SDD/SBI." },
        ["vpc_update"] = new() { Cat = ArchCategory.Hub, Title = "Mise à jour du statut VPC", Detail = "kubapay", DetailSelect = "kp_sbi", Text = "Le statut trié est reversé vers SDD/SBI pour mettre à jour le statut de la VPC -- voir le détail KubaPay pour le rôle complet de SBI." },
        ["prepare"] = new() { Cat = ArchCategory.Pipeline, Title = "Prepare+", Detail = "prepare", DetailSelect = "pp_prepare", Text = "Composant on-premise (pas AWS), confirmé par le schéma de référence du cycle de vie d'une UD : deux dossiers d'entrée distincts, DATA_IN\\TPV (déposé par SDD, pas directement par le TPV) et DATA_IN\\EMB (déposé directement par les équipements embarqués) -- voir le détail WS Vente pour la chaîne TPV/SDD complète. En sortie, deux chemins confirmés : des fichiers « flat » (Val, Vte, Ctl, Stop, Service) déposés directement dans le même bucket S3 datalake/In que la chaîne moderne (voir le détail UD Manager), et un flux distinct (IC, postpaiement, supervision) vers Bulk -- des données administratives/de supervision, pas des UD de vente/validation/contrôle, qui elles ne passent plus que par UD Manager aujourd'hui." },
        ["pp_sdd"] = new() { Cat = ArchCategory.Pipeline, Title = "SDD", Text = "Dépose ses fichiers dans le dossier DATA_IN\\TPV de Prepare+ -- le flux TPV passe par SDD, pas directement par Prepare+. Voir le détail WS Vente pour le chemin complet (TPV → SDD) et les autres rôles de SDD." },
        ["pp_emb"] = new() { Cat = ArchCategory.Source, Title = "EMB (pupitres, valideurs)", Text = "Pupitres et valideurs embarqués. Déposent leurs propres fichiers dans un dossier distinct, DATA_IN\\EMB -- confirmé par le schéma de référence, non représenté ailleurs dans ce module." },
        ["pp_prepare"] = new() { Cat = ArchCategory.Pipeline, Title = "Prepare+", Text = "Lit deux dossiers d'entrée distincts : DATA_IN\\TPV (déposé par SDD, pas directement par le TPV) et DATA_IN\\EMB (déposé directement par les équipements embarqués). Transforme, bulke et intègre leur contenu, puis le distribue selon deux chemins distincts : des fichiers « flat » (Val, Vte, Ctl, Stop, Service) vers le bucket S3 datalake/In d'UD Manager, et un flux administratif/de supervision (IC, postpaiement, supervision) vers Bulk -- voir le détail WS Vente pour ses autres rôles (VPC, UD Control du PDC)." },
        ["pp_udm_s3"] = new() { Cat = ArchCategory.Integration, Title = "S3 UD Manager datalake/In", Detail = "udm", DetailSelect = "udm_s3in", Text = "Même bucket S3 que l'ingestion moderne (Lambda fn-udmanager-api) -- Prepare+ y dépose directement ses fichiers « flat » de la chaîne legacy, en parallèle. Voir le détail UD Manager pour le reste du pipeline." },
        ["pp_bulk"] = new() { Cat = ArchCategory.Pipeline, Title = "Bulk (administratif)", Text = "Reçoit de Prepare+ un flux distinct de « IC » (sigle non confirmé), postpaiement et supervision -- des données administratives/de supervision, à ne pas confondre avec le Bulk de la pipeline SIL historique (UD de vente/validation/contrôle), qui ne reçoit plus rien directement de Prepare+ aujourd'hui (voir le détail SIL)." },
        ["gds_localisation"] = new() { Cat = ArchCategory.Source, Title = "Localisation (personne ou équipement)", Text = "Une localisation de stock GDS est soit une personne (agent), soit un équipement de vente (TPV...) : chacune a son propre niveau de stock physique (titres, cartes...), cloisonné par société. Consulte son état de stock, reçoit des approvisionnements et des affectations depuis d'autres localisations (mouvements), en attente d'acceptation avant d'être réellement transférés -- refusables en tout ou partie." },
        ["gds_ws"] = new() { Cat = ArchCategory.Pipeline, Title = "WS GDS", Text = "Webservice legacy, optionnel -- activé via le flag BILAN_STOCK côté TPV ; confirmé absent sur certains déploiements (ex. Bretagne). Suivi des stocks physiques : approvisionnement, mouvements entre localisations, inventaire (régularisation par rapport au théorique), seuils d'alerte min/max. Décrémenté aussi automatiquement, par le système central, lors de l'intégration d'une vente portant sur un produit géré en stock -- indépendamment des mouvements manuels. Hébergé en IIS sur le serveur on-premise APP -- distinct du COM qui porte WS Vente et ses autres webservices legacy (voir le détail WS Vente)." },
        ["gds_sbi"] = new() { Cat = ArchCategory.Pipeline, Title = "SBI", Detail = "kubapay", DetailSelect = "kp_sbi", Text = "Les mouvements de stock (approvisionnement, affectation, régularisation d'inventaire) sont stockés dans SBI : tables T_MOUVEMENT et T_MOUVEMENT_COMPLEXE -- voir le détail KubaPay pour le reste du rôle de SBI." },
        ["wscustomer"] = new() { Cat = ArchCategory.Source, Title = "WS Customer (legacy)", Detail = "wscustomer", DetailSelect = "wsc_ws", Text = "Autre webservice legacy colocalisé en IIS avec WS Vente sur le serveur on-premise COM -- confirmé par la table de fonctionnalités TPV KP 1.2 et par une page d'exploitation listant Sale/Customer/Media sur ce même serveur. La recherche et la lecture/création/modification de la fiche client passent par l'API Gateway vers WS Customer ; la recherche société/agent/billettique et les champs billettique non couverts par WS Customer passent par un service local au TPV -- voir le détail pour les deux chemins complets." },
        ["wsc_tpv"] = new() { Cat = ArchCategory.Source, Title = "TPV", Text = "Pour la fiche client, interroge deux chemins distincts : WS Customer (recherche, lecture, création, modification -- champs standards : nom, prénom, date de naissance, adresse, téléphone, email, photo, historique) et un service local au TPV (recherche société/agent/billettique, aide à la saisie d'adresse, listes de référence : civilité, statut marital, statut CSP, établissement scolaire... -- lues au démarrage et mises en cache mémoire). Une option de configuration (AgentAsCustomer) peut forcer toutes les recherches à passer par ce service local." },
        ["wsc_ws"] = new() { Cat = ArchCategory.Pipeline, Title = "WS Customer", Text = "Webservice legacy hébergé en IIS sur le serveur on-premise COM -- colocalisé avec WS Vente et WS Media (voir le détail WS Vente). Deux versions de l'interface existent : REST (actuelle) et SOAP (quasi plus utilisée par les clients, mais conservée pour la rétrocompatibilité du module VPC). Fournit à la fiche client ses champs standards (nom, prénom, date de naissance, adresse, téléphone, email, photo, historique des transactions) ; les champs liés à la société et à la billettique restent hors de son périmètre, couverts par un service local au TPV." },
        ["wsc_local"] = new() { Cat = ArchCategory.Pipeline, Title = "Service local TPV", Text = "Gère tout ce que WS Customer ne couvre pas pour la fiche client : recherche société/agent/billettique, aide à la saisie d'adresse, et les listes de référence (civilité, lien client, statut marital, statut CSP, statut dossier, établissement scolaire...) chargées au démarrage du TPV et mises en cache mémoire." },
        ["wsc_sbi"] = new() { Cat = ArchCategory.Pipeline, Title = "SBI", Detail = "kubapay", DetailSelect = "kp_sbi", Text = "WS Customer s'appuie directement sur SBI (connexion Oracle via l'alias TNS « EBRIO », le nom du socle d'origine pré-Kuba) -- voir le détail KubaPay pour le reste du rôle de SBI." },
        ["wsmedia"] = new() { Cat = ArchCategory.Source, Title = "WS Media (legacy)", Detail = "wsmedia", DetailSelect = "wsm_ws", Text = "Encore un autre webservice legacy colocalisé en IIS avec WS Vente et WS Customer sur le serveur on-premise COM -- même table de fonctionnalités TPV KP 1.2, même page d'exploitation. Le TPV y accède via l'API Gateway pour le porteur d'une carte, son attribution, sa création et une demande de mise en liste noire ; l'acquittement de ces deux dernières opérations et la liste des supports à invalider passent par SDD, hors de ce schéma. Second appelant confirmé, hors TPV : le moteur de vente (WSSales) lui-même, en direct, lors d'une vente qui crée ou attribue un média." },
        ["wsm_tpv"] = new() { Cat = ArchCategory.Source, Title = "TPV", Text = "Pour un média (carte), passe par l'API Gateway vers WS Media : récupération du porteur, attribution, création (doublée d'un accès direct à la base centrale) et demande de mise en liste noire. L'acquittement de la création et de la mise en liste noire, ainsi que la liste des supports à invalider, passent par SDD -- voir le détail WS Vente." },
        ["wsm_ws"] = new() { Cat = ArchCategory.Pipeline, Title = "WS Media", Text = "Webservice legacy hébergé en IIS sur le serveur on-premise COM -- colocalisé avec WS Vente et WS Customer (voir leurs détails). Gère le porteur d'une carte, son attribution, sa création et les demandes de mise en liste noire, pour le compte du TPV (via l'API Gateway) et aussi du moteur de vente WSSales, qui l'appelle en direct (serveur à serveur) lors d'une vente créant ou attribuant un média." },
        ["wsm_sbi"] = new() { Cat = ArchCategory.Pipeline, Title = "SBI", Detail = "kubapay", DetailSelect = "kp_sbi", Text = "Les cartes et leurs zones (environnement, porteur, contrat, compteur...) sont stockées dans SBI : tables CRD et CRDCZONE ; les mises en liste noire dans LISTENOIRE -- voir le détail KubaPay pour le reste du rôle de SBI." },
        ["wsauth"] = new() { Cat = ArchCategory.Source, Title = "Authentification (legacy)", Detail = "wsauth", DetailSelect = "wsa_ga", Text = "WS GA (« Gestion des Accès »), le service d'authentification legacy déjà mentionné dans le détail WS Vente -- colocalisé en IIS avec WS Vente, Customer et Media sur le serveur COM. Vérifie le couple login/mot de passe en base (pas dans l'annuaire), ouvre une session en mémoire, puis fait correspondre les rôles de l'utilisateur, via un annuaire LDAP, aux web méthodes autorisées. Sert aussi de point de configuration partagé : les autres webservices legacy lui demandent leurs propres informations de connexion base centrale et LDAP. Les comptes qu'il gère sont les mêmes comptes applicatifs legacy que la page d'introduction Keycloak Kuba confirme vouloir progressivement fédérer (SSO, JWT) pour les nouvelles applications (CB2D, SDH, TPV Web) -- WS GA reste la référence pour les applications legacy non encore migrées." },
        ["wsa_tpv"] = new() { Cat = ArchCategory.Source, Title = "TPV", Text = "Authentifie son utilisateur auprès de WS GA avec un login et un mot de passe, pour ouvrir une session et charger ses droits." },
        ["wsa_ga"] = new() { Cat = ArchCategory.Pipeline, Title = "WS GA", Text = "Webservice legacy (« Gestion des Accès ») hébergé en IIS sur le serveur on-premise COM -- colocalisé avec WS Vente, WS Customer et WS Media (voir leurs détails). Une première méthode vérifie le couple login/mot de passe en base (pas dans l'annuaire) et ouvre une session en mémoire (6h par défaut) ; une seconde lit ensuite les rôles de l'utilisateur en base puis les fait correspondre, via l'annuaire LDAP, aux web méthodes autorisées. Fournit aussi aux autres webservices legacy leurs informations de connexion base centrale et LDAP (rôle de configuration partagée)." },
        ["wsa_sbi"] = new() { Cat = ArchCategory.Pipeline, Title = "SBI", Detail = "kubapay", DetailSelect = "kp_sbi", Text = "Le couple login/mot de passe de l'utilisateur, ainsi que ses rôles, sont vérifiés en base -- voir le détail KubaPay pour le reste du rôle de SBI." },
        ["wsa_ldap"] = new() { Cat = ArchCategory.Pipeline, Title = "Annuaire LDAP", Text = "Annuaire (partition dédiée) qui fait correspondre les rôles d'un utilisateur, une fois lus en base, aux web méthodes auxquelles ils donnent accès. Les comptes qu'il référence sont les comptes applicatifs legacy -- ceux que Keycloak vise aujourd'hui à fédérer progressivement pour les nouvelles applications." },
        ["wspublicapi"] = new() { Cat = ArchCategory.Source, Title = "PublicAPI (legacy)", Detail = "wspublicapi", DetailSelect = "wpa_api", Text = "Encore un webservice legacy colocalisé en IIS sur le serveur COM (confirmé par la même capture IIS que WS Vente/Customer/Media). Contrairement à ceux-ci, c'est une façade REST sécurisée par OAuth2, qui embarque des clients REST typés vers plusieurs autres webservices legacy : Customer, Media (y compris liste noire et jeton de carte bancaire pour un rechargement à distance), RemoteSale (cycle de rechargement à distance : demande d'encodage puis accusé) et FareCalculation. Sourcé depuis la documentation technique partagée du socle Vix/eBrio (projet régional Afrique du Sud) -- aucun usage France/Kuba confirmé n'a été trouvé pour ce webservice ; seule sa présence sur le serveur COM est confirmée pour ce déploiement." },
        ["wpa_client"] = new() { Cat = ArchCategory.Source, Title = "Client externe", Text = "Client distant (hors TPV/Boutique) consommant l'API REST de PublicAPI -- confirmé par la documentation partagée : rechargement à distance d'un média par jeton de carte bancaire (PAN tokenisé), achat en libre-service de bons/vouchers." },
        ["wpa_api"] = new() { Cat = ArchCategory.Pipeline, Title = "WS PublicAPI", Text = "Webservice legacy hébergé en IIS sur le serveur on-premise COM -- colocalisé avec WS Vente, Customer et Media (voir leurs détails). Façade REST sécurisée par OAuth2 (jeton via clé d'API + jeton Bearer, droits numérotés par opération), qui embarque des clients REST typés vers plusieurs autres webservices legacy pour exposer leurs fonctions en REST plutôt qu'en SOAP." },
        ["wpa_backend"] = new() { Cat = ArchCategory.Pipeline, Title = "Webservices legacy", Text = "Ensemble de webservices legacy que PublicAPI expose en REST : Customer (fiche client), Media (carte, liste noire, jeton de carte bancaire), RemoteSale (rechargement à distance) et FareCalculation (FCA : passage, sortie, frais d'accès) -- voir leurs propres détails pour leur rôle complet." },
        ["wsqrv"] = new() { Cat = ArchCategory.Source, Title = "WS QRV (legacy)", Detail = "wsqrv", DetailSelect = "wq_qrv", Text = "Encore un webservice legacy colocalisé en IIS sur le serveur COM (confirmé par la doc des variables d'environnement du moteur de vente). Sert à vendre des billets 1 voyage matérialisés par un QR code, sur le canal de vente mobile. WS Vente crée le ticket et le passe en statut « à valider » lors de la vente ; plus tard, une tierce partie déclenche le calcul des dates de validité et la génération du QR (buffer chiffré, format JWT, stocké en base -- un rejeu renvoie le même buffer). Le webservice ne génère lui-même aucun évènement de validation ; sur le terrain, ces tickets sont comptés comme des correspondances." },
        ["wq_vente"] = new() { Cat = ArchCategory.Source, Title = "WS Vente (vente mobile)", Text = "Lors d'une vente sur le canal mobile (traité comme une boutique supplémentaire), crée le ticket QR puis le passe en statut « à valider » -- produit et commande sont alors auto-validés. Voir le détail WS Vente pour son rôle complet." },
        ["wq_tiers"] = new() { Cat = ArchCategory.Source, Title = "Tierce partie", Text = "Déclenche la génération du QR une fois le ticket créé -- vraisemblablement le canal de vente mobile lui-même, pour obtenir le visuel à afficher au client." },
        ["wq_qrv"] = new() { Cat = ArchCategory.Pipeline, Title = "WS QRV", Text = "Webservice legacy (QRCodeService) hébergé en IIS sur le serveur on-premise COM. Deux temps : à la vente, crée le ticket et son statut (méthode et durée de validité en paramètre) ; plus tard, sur demande d'un tiers, calcule les dates de validité définitives et génère le QR lui-même (buffer chiffré, format JWT) -- un rejeu renvoie le même buffer sans reconstruction. Ne génère aucun évènement de validation lui-même." },
        ["wq_sbi"] = new() { Cat = ArchCategory.Pipeline, Title = "SBI", Detail = "kubapay", DetailSelect = "kp_sbi", Text = "Le ticket QR, son statut et le buffer chiffré du QR généré y sont stockés -- voir le détail KubaPay pour le reste du rôle de SBI." },
        ["pdc_device"] = new() { Cat = ArchCategory.Source, Title = "PDC", Text = "Portable de Contrôle (PAX en mode contrôle). Deux flux distincts et indépendants : les statistiques de contrôle (PV, infractions) remontent vers Prepare+ puis UD Manager sous forme d'« UD Control » (voir le détail WS Vente pour le contexte SDD/TPV) ; les images brutes de PV partent séparément vers le relais Concentrateur/FLOW/S3 (~13h00). En retour, le PDC reçoit du même relais la base fraudeurs chiffrée (~05h30), régénérée par la Lambda Titan à chaque import." },
        ["pdc_prepare"] = new() { Cat = ArchCategory.Pipeline, Title = "Prepare+", Detail = "prepare", DetailSelect = "pp_prepare", Text = "Composant on-premise, pas AWS. Reçoit ici les statistiques de contrôle (PV, infractions) du PDC et les transmet à UD Manager sous forme d'« UD Control », distincte de l'« UD vente » -- voir le détail WS Vente pour les autres rôles de Prepare+ (ventes TPV, VPC), et le détail Prepare+ pour ses dossiers d'entrée/sortie complets." },
        ["pdc_udmanager"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Detail = "udm", Text = "Reçoit ici l'« UD Control » (PV, infractions) du PDC via Prepare+, puis notifie le domaine Fraud par SNS pour chaque UD consolidée pertinente -- voir le détail UD Manager pour le pipeline complet." },
        ["pdc_fraud"] = new() { Cat = ArchCategory.Fraud, Title = "Fraud", Detail = "fraud_inspection", DetailSelect = "fi_sns", Text = "Notifié via SNS à chaque UD consolidée pertinente, pour la détection de fraude -- confirmé par la state machine AWS d'ingestion (voir le détail). Exporte aussi, depuis sa propre base PostgreSQL, des flux vers S3 (dont « inspection » fait partie) -- voir ci-contre. Troisième entrée, non représentée ici : l'amende saisie directement au TPV, via API Fraud -- confirmé par la table de fonctionnalités TPV KP 1.2." },
        ["pdc_fraud_export"] = new() { Cat = ArchCategory.Fraud, Title = "S3 export (reporting)", Text = "kpm-<env>-reporting-export-data/<env>/<flux>/ -- export périodique du domaine Fraud, depuis sa base PostgreSQL, vers son propre espace de reporting S3." },
        ["fi_sns"] = new() { Cat = ArchCategory.Source, Title = "SNS topic-core-domain-inspection", Text = "Abonnement du domaine Fraud à l'extraction « Domain » d'UD Manager (voir le détail UD Manager) -- un topic par type d'UD, confirmé ici pour « inspection » (les statistiques de contrôle du PDC)." },
        ["fi_validator"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda FraudDomain-UDValidator", Text = "Reçoit l'UD depuis le topic SNS et déclenche deux traitements en parallèle, confirmés par la state machine Step Functions : une sauvegarde brute dans S3, et une vérification du statut avant toute persistance." },
        ["fi_s3backup"] = new() { Cat = ArchCategory.Integration, Title = "S3 frauddomain-inspection (IncomingData)", Text = "Copie brute de chaque UD reçue, systématique, indépendante du résultat de la validation -- déposée sous IncomingData/{S3Key}." },
        ["fi_consumer"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda FraudDomain-UDConsumer", Text = "N'est appelé que si le statut de l'UD est « Success ». Persiste en base Aurora ; en cas d'échec d'insertion, l'UD part dans la même file d'erreurs que les statuts invalides, plutôt que d'être silencieusement perdue." },
        ["fi_survey"] = new() { Cat = ArchCategory.Fraud, Title = "Survey (ignoré)", Text = "Statut « Survey » : traitement terminé avec succès côté Step Functions, mais sans aucune persistance -- l'UD est délibérément ignorée, distincte d'un échec." },
        ["fi_errors"] = new() { Cat = ArchCategory.Fraud, Title = "SQS frauddomain-Inspection-errors", Text = "Reçoit deux cas distincts : un statut autre que Success/Survey (message invalide), ou un échec d'insertion en base Aurora après un statut Success -- les deux terminent la state machine en échec (Fail)." },
        ["fi_aurora"] = new() { Cat = ArchCategory.Hub, Title = "Aurora (base Fraud)", Text = "Persistance finale de l'UD « inspection » validée, côté domaine Fraud -- confirmé par la state machine AWS. Confirmé aussi par un scénario de test Confluence : c'est cette même base (table « fines ») que la Lambda FraudDomain-StartImportExport lit directement pour générer les exports Fines/SettledFines vers Titan (voir le détail PDC)." },
        ["pdc_concentrateur"] = new() { Cat = ArchCategory.Integration, Title = "Concentrateur public", Text = "Relais SFTP public, pivot entre le monde externe (PDC, Titan) et l'écosystème AWS -- Titan n'a pas d'accès direct à AWS. Porte les 5 flux Titan dans les deux sens, sur un planning quotidien précis : images PV brutes et fichier fraudeurs/PV à régler en entrée (~13h00-13h55), PV émis/réglés et contrôles en sortie (~03h20-04h00), base fraudeurs chiffrée en sortie vers le PDC (~05h25-05h30). Ne fait aucun traitement métier -- seulement collecte/relais (SyncBackPro)." },
        ["pdc_flow"] = new() { Cat = ArchCategory.Integration, Title = "Serveur FLOW", Text = "Zone tampon (FraudDomaineTemp) entre le Concentrateur public et S3, dans les deux sens : collecte depuis le Concentrateur et injection dans S3 côté import, récupération depuis S3 et publication vers le Concentrateur côté export. Aucun traitement métier, confirmé par un planning détaillé (horaires par flux)." },
        ["pdc_s3"] = new() { Cat = ArchCategory.Integration, Title = "S3 intégration", Text = "Dépôt des fichiers échangés avec Titan, structuré par flux (IncomingData/FineImages, integration/import/{offenders|fines}, integration/export/{fines|inspections|SettledFines}/10/...) -- confirmé par l'AppConfig réel du projet et par un planning détaillé. Pour les flux Fines/SettledFines/Inspections, le contenu est généré par la Lambda à partir de la base Fraud (Aurora, voir pdc_fraud) ; le relais Concentrateur/FLOW ci-dessous ne fait que transporter le fichier résultant vers/depuis le monde externe (Titan n'ayant pas d'accès direct à AWS)." },
        ["pdc_lambda"] = new() { Cat = ArchCategory.Integration, Title = "Lambda FraudDomain-StartImportExport", Detail = "titan_files", Text = "Orchestre l'import/export des flux fraude vers/depuis Titan (exports Inspections/Fines/SettledFines, imports Fines/OffenderBase), configurés dans AWS AppConfig (profil fraud-importexport, un S3Path par flux). Depuis l'itération CDK 2502, ce traitement est entièrement côté AWS -- le composant historique « WS fraud » n'existe plus. Confirmé en détail par la spec fonctionnelle Titan Fraudes -- voir le détail : Inspections = Export Sessions de Contrôle, Fines = Export des PV (export) / Import PV à régler (import), SettledFines = Export Règlement PV, OffenderBase = Import BDD Fraudeurs. Deux mécanismes distincts, tous deux confirmés : le contenu des exports Fines/SettledFines/Inspections est généré en lisant directement la base Fraud (Aurora, ci-dessus) ; le fichier résultant est ensuite transporté vers/depuis Titan via le relais Concentrateur/FLOW/S3 (planning quotidien détaillé), qui sert les 5 flux et pas seulement les images." },
        ["pdc_titan"] = new() { Cat = ArchCategory.KubaPay, Title = "Titan", Detail = "titan_files", Text = "Reçoit (exports) et dépose (imports) ses fichiers via le relais Concentrateur public ↔ Serveur FLOW ↔ S3, sur un planning quotidien fixe (ex. PV émis relayé ~03h40-03h50, PV à régler déposé ~13h50-13h55) -- Titan n'a pas d'accès direct à AWS. La donnée du PV elle-même (Fines/SettledFines/Inspections) est générée/consommée par la Lambda depuis/vers la base Fraud (Aurora, alimentée via UD Manager → SNS) ; ce relais n'assure que le transport du fichier résultant. Intégré côté AWS depuis l'itération CDK 2502. Chemin distinct de la vente Titan (webhook KubaPay) -- voir le détail KubaPay." },
        ["nexum"] = new() { Cat = ArchCategory.Nexum, Title = "Nexum", Text = "Partenaire d'interopérabilité (CBT). Reçoit de Kuba la gamme tarifaire, la topologie (GTFS), les zones et les dates de débrayage pour reproduire le comportement attendu, et remonte ses propres validations. Expose aussi des API de distribution, gestion client et médias." },
        ["nexumint"] = new() { Cat = ArchCategory.Integration, Title = "NexumIntegration (AWS)", Detail = "nexum", Text = "Brique AWS côté Kuba (pas chez Nexum) qui fait le pont dans les deux sens : récupère les validations Nexum par webhook et les consolide pour UD Manager, et synchronise vers Nexum la topologie, les zones, la gamme tarifaire et les dates de débrayage à partir du kubacache -- voir le détail pour les deux chaînes complètes." },
        ["udmanager"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Detail = "udm", Text = "Point d'entrée central de toutes les UD (ventes, validations, contrôles), quelle que soit leur source. Dédoublonne, valide et consolide chaque UD avant de la distribuer vers les pipelines en aval." },
        ["pipeline_bulk"] = new() { Cat = ArchCategory.Pipeline, Title = "Bulk", Detail = "sil", DetailSelect = "sil_bulk", Text = "Télécharge les UD extraites par UD Manager (datalake/ExtractionXML) et les range dans les 7 tables brutes T_SILR1, par type (service, stop, validation, inspection, order...). Première étape de la pipeline historique de reconstruction de session -- en KP1.2, elle ne traite plus qu'une minorité des flux, l'essentiel partant désormais directement vers Analytic." },
        ["pipeline_sil"] = new() { Cat = ArchCategory.Pipeline, Title = "SIL", Detail = "sil", DetailSelect = "sil2_session", Text = "Reconstruit la session complète à partir des tables brutes : T_SILR1 → T_SILR2 (table tampon) → T_SILA (session validée, prête pour LGT). Le mapping exact (quelle table source alimente quelle table de session) est visible dans le détail AWS. Pipeline historique, minoritaire en KP1.2." },
        ["pipeline_lgt"] = new() { Cat = ArchCategory.Pipeline, Title = "Logitran (LGT)", Detail = "sil", DetailSelect = "lgt_session", Text = "Tables finales T_(LGT) : la session reconstruite par SIL, complète et unique, prête à être lue -- notamment par KubaPay. En KP1.2, LGT ne reçoit plus qu'une minorité des UD ; Analytic est devenu le chemin majoritaire." },
        ["analytic"] = new() { Cat = ArchCategory.Report, Title = "Analytic → Redshift → QuickSight", Detail = "analytic", DetailSelect = "an_glue", Text = "Depuis l'archive UD Manager : Kinesis Firehose (un flux par type d'UD) convertit en Parquet sur S3, puis des jobs AWS Glue chargent quotidiennement (J+1) le schéma analytics de Redshift, avec cloisonnement Tenant / CGM / Délégataire. QuickSight expose ensuite 16 tableaux de bord standards (ventes, fréquentation, contrôles...). En KP1.2, c'est le chemin majoritaire pour la donnée consolidée -- la pipeline historique Bulk/SIL/LGT ne traite plus qu'une minorité des flux. CCH et KubaView ont chacun leur propre pipeline de reporting, distinct de celui-ci." },
        ["fraud"] = new() { Cat = ArchCategory.Fraud, Title = "Fraud", Detail = "pdc", DetailSelect = "pdc_fraud", Text = "Notifié via SNS à chaque UD consolidée pertinente, pour la détection de fraude -- confirmé par la state machine AWS d'ingestion (un Lambda Validator par type d'UD, voir le détail Fraud/Inspection). Le domaine Fraud exporte aussi, depuis sa propre base PostgreSQL vers S3 (kpm-<env>-reporting-export-data/<env>/<flux>/), des flux dont « inspection » fait partie. Titan traite séparément les PV et contrôles (relais Concentrateur public ↔ Serveur Flow ↔ S3 ↔ Titan, intégré côté AWS depuis l'itération CDK 2502) -- voir le détail PDC, qui réunit ces deux entrées. Troisième entrée, confirmée côté TPV (table de fonctionnalités TPV KP 1.2) : l'amende saisie au TPV part directement vers API Fraud, indépendamment des deux autres." },
        ["kubapay"] = new() { Cat = ArchCategory.KubaPay, Title = "KubaPay", Detail = "kubapay", DetailSelect = "kp_webhook", Text = "Le back-office produit : une fois l'UD distribuée par la Queue SNS, le domaine Financial l'archive et déclenche les événements métier (Finance : order.received ; Contract : validation.received). Un WebHook interne redistribue ensuite ces événements vers Titan (ventes), CCH (répartition des recettes) et Compensation." },
        ["cityway_integration"] = new() { Cat = ArchCategory.Integration, Title = "KP Cityway Integration", Detail = "cityway", Text = "Export périodique des tables de reporting (JSON, zippé), depuis une base analytics dédiée (Data analytics database, compte AWS Kubapay) vers un bucket S3, synchronisé par Cityway après authentification puis accusé de réception via API Gateway -- voir le détail pour le cycle de vie complet (S3 tampon, archivage Glacier)." },
        ["cityway"] = new() { Cat = ArchCategory.Partner, Title = "Cityway", Text = "Partenaire qui vient chercher les données analytiques exportées quotidiennement par KubaPay, à la fréquence de son choix, via l'AWS CLI." },

        ["udm_sources"] = new() { Cat = ArchCategory.Source, Title = "Sources", Text = "Terminaux, Nexum (côté NexumIntegration) et WS Vente appellent chacun leur propre API Gateway." },
        ["udm_apigw"] = new() { Cat = ArchCategory.Integration, Title = "API Gateway", Text = "DataIntegration-API (terminaux, WS Vente) et DataIntegrationPrivate-API (Nexum, eO) : un point d'entrée HTTP par type de source. Remplace une architecture plus ancienne (URI vers SQS directement) depuis simplifiée." },
        ["udm_lambda"] = new() { Cat = ArchCategory.Integration, Title = "Lambda fn-udmanager-api", Text = "Convertit la requête reçue en modèle interne et la dépose dans le datalake. En cas d'échec, l'erreur part dans un bucket dédié (api-input)." },
        ["udm_s3in"] = new() { Cat = ArchCategory.Integration, Title = "S3 datalake/In", Text = "Dépôt brut de toutes les UD, avant tout traitement. Confirmé par le schéma de référence : Prepare+ y dépose aussi directement ses fichiers « flat » (chaîne legacy), en parallèle de l'ingestion Lambda ci-contre -- voir le détail Prepare+." },
        ["udm_sqs"] = new() { Cat = ArchCategory.Integration, Title = "SQS sqs-udmanager-in", Text = "File d'attente qui déclenche la consolidation, avec jusqu'à plusieurs instances en parallèle." },
        ["udm_ecs"] = new() { Cat = ArchCategory.Hub, Title = "ECS ecs-udmanager", Detail = "udm_ecs_internal", Text = "Service de consolidation, dans l'ordre -- confirmé par le schéma de référence du cycle de vie d'une UD : validations technique puis fonctionnelle ; dédoublonnage (technique, fonctionnel, hash -- DynamoDB dbtable-UDManager-DuplicateToCatalog, un doublon détecté part en DLQ puis vers un outil de correction/réinjection manuel, selon un schéma d'architecture vu sur un projet, à confirmer ailleurs) ; puis consolidation du modèle en s'appuyant sur KubaCache (Redis, cluster ElastiCache « redis-kubacache ») et directement sur la base KubaPay pour les données de référence. Pour un modèle de vente, la consolidation applique 4 passes successives, dans l'ordre -- confirmé par une page officielle d'architecture (ConsolidationProcess) : Agent (si l'agent est connu mais sans société, elle est reprise depuis l'appareil), OperationCodeType (le code d'opération et son type se déduisent l'un de l'autre selon ce qui est déjà renseigné ; une absence de correspondance part en exception), Balance (si le solde « avant » manque alors que « après » et l'écart sont connus, il est recalculé à partir de ces deux valeurs), puis TicketingInformation. Une étape dédiée, « UD Manager Extraction », suit juste après l'archivage (voir ci-contre)." },
        ["ecsi_valtech"] = new() { Cat = ArchCategory.Pipeline, Title = "Validation technique", Text = "Première étape de la consolidation ECS (ecs-udmanager) : validation technique de l'UD -- confirmée par le schéma de référence du cycle de vie d'une UD." },
        ["ecsi_valfonc"] = new() { Cat = ArchCategory.Pipeline, Title = "Validation fonctionnelle", Text = "Seconde étape : validation fonctionnelle de l'UD, une fois la validation technique passée." },
        ["ecsi_dedup"] = new() { Cat = ArchCategory.Pipeline, Title = "Dédoublonnage", Text = "Dédoublonnage (technique, fonctionnel, hash) via la table DynamoDB dbtable-UDManager-DuplicateToCatalog. Si aucun doublon n'est détecté, l'UD poursuit vers la consolidation du modèle ; sinon elle part en DLQ (voir ci-contre)." },
        ["ecsi_dlq"] = new() { Cat = ArchCategory.Fraud, Title = "DLQ (doublon détecté)", Text = "Un doublon détecté par le dédoublonnage part dans cette DLQ -- selon un schéma d'architecture vu sur un projet, à confirmer ailleurs pour ce déploiement." },
        ["ecsi_dlqtool"] = new() { Cat = ArchCategory.Fraud, Title = "Outil de correction / réinjection manuelle", Text = "Depuis la DLQ, un outil de correction/réinjection manuel permet de traiter le doublon -- même réserve que pour la DLQ elle-même : vu sur un projet, à confirmer ailleurs pour ce déploiement." },
        ["ecsi_consolidation"] = new() { Cat = ArchCategory.Hub, Title = "Consolidation du modèle", Text = "S'appuie sur KubaCache (Redis, cluster ElastiCache « redis-kubacache ») et directement sur la base KubaPay pour les données de référence. Pour un modèle de vente spécifiquement, applique ensuite 5 passes successives, dans l'ordre (voir ci-contre)." },
        ["ecsi_agent"] = new() { Cat = ArchCategory.Pipeline, Title = "1. Agent", Text = "1ère passe de la consolidation d'un modèle de vente : Agent -- si l'agent est connu mais sans société, celle-ci est reprise depuis l'appareil." },
        ["ecsi_opcode"] = new() { Cat = ArchCategory.Pipeline, Title = "2. OperationCodeType", Text = "2e passe : OperationCodeType -- le code d'opération et son type se déduisent l'un de l'autre selon ce qui est déjà renseigné ; une absence de correspondance part en exception." },
        ["ecsi_balance"] = new() { Cat = ArchCategory.Pipeline, Title = "3. Balance", Text = "3e passe : Balance -- si le solde « avant » manque alors que « après » et l'écart sont connus, il est recalculé à partir de ces deux valeurs." },
        ["ecsi_ticketing"] = new() { Cat = ArchCategory.Pipeline, Title = "4. TicketingInformation", Text = "4e et dernière passe de la consolidation d'un modèle de vente -- règle non détaillée plus avant ici. Confirmé par une page officielle d'architecture (ConsolideTicketingInformations) ; la 5e passe « ItemInconsistency » qui figurait ici (recherche antérieure à cette fenêtre de travail) n'est pas listée par cette source et a été retirée." },
        ["udm_error"] = new() { Cat = ArchCategory.Fraud, Title = "S3 error (automatic / manual)", Text = "UD en échec. Un planificateur EventBridge relance automatiquement le traitement toutes les 6 heures via la Lambda « UD Manager Retry », jusqu'à 5 tentatives par UD ; au-delà, ou pour les erreurs « manual » d'emblée, une intervention est nécessaire. Une interface plus avancée (connexion, dashboard, templates de correctifs à appliquer) a été envisagée mais n'a pas été retenue à ce jour. Attention lors d'un rejeu manuel depuis ce bucket : si le fichier source n'est pas aussi supprimé, l'UD peut repartir en doublon." },
        ["udm_archive"] = new() { Cat = ArchCategory.Report, Title = "S3 archive", Text = "UD consolidée avec succès, archivée par tenant / société / date. De là, 4 extractions repartent : Analytic (→ Kinesis Firehose → Redshift), Domain (→ SNS topic-core-domain-{type}), Retention et Annexe (→ datalake/ExtractionXML, lu ensuite par Bulk pour la pipeline SIL/LGT)." },
        ["udm_lambda_s3tosqs"] = new() { Cat = ArchCategory.Integration, Title = "Lambda fn-udmanager-s3tosqs", Text = "Relit le dépôt brut S3 datalake/In et repousse chaque UD vers la SQS sqs-udmanager-in -- un second chemin d'alimentation de la queue, parallèle à l'appel direct depuis fn-udmanager-api, confirmé par le schéma de référence. Sauvegarde aussi une copie dans datalake/archive/In au passage." },
        ["udm_archive_in"] = new() { Cat = ArchCategory.Report, Title = "S3 datalake/archive/In", Text = "Copie de sauvegarde déposée par fn-udmanager-s3tosqs lors de la relecture de datalake/In -- distinct du bucket d'archive final (par Tenant/Société/Date), qui lui n'est alimenté qu'après consolidation réussie." },

        ["ni_src"] = new() { Cat = ArchCategory.Nexum, Title = "Nexum (webhook)", Text = "Nexum déclenche un appel webhook vers Kuba dès qu'une nouvelle validation existe côté CBT." },
        ["ni_lfc"] = new() { Cat = ArchCategory.Integration, Title = "Lambda Valid.FileCreationApi", Text = "S'abonne à POST /nexum/api/v1/validations/filecreation-stream et dépose chaque validation reçue dans S3. En complément, une lambda de rattrapage (Valid.History) relit toutes les 24h les validations encore non matérialisées (vérifiées via DynamoDB), au cas où un webhook aurait été manqué." },
        ["ni_s3in"] = new() { Cat = ArchCategory.Integration, Title = "S3 nexumintegration/In", Text = "Dépôt brut : nexumintegration/In/validation-nexum-[GUID].json" },
        ["ni_s2sproc"] = new() { Cat = ArchCategory.Integration, Title = "Lambda S3ToSQS-Processing", Text = "Déclenchée à chaque dépôt S3, envoie un message SQS avec l'URI du fichier (jusqu'à 10 instances en parallèle)." },
        ["ni_sqsproc"] = new() { Cat = ArchCategory.Integration, Title = "SQS sqs-processing", Text = "File d'attente de traitement." },
        ["ni_valproc"] = new() { Cat = ArchCategory.Integration, Title = "Lambda Validation.Processing", Text = "Vérifie les doublons (DynamoDB) -- un doublon est déplacé dans nexumintegration/Duplicata/aaaa/mm/jj/ sans traitement -- et consolide la validation selon les règles métier Kuba (compteur de transaction, code session, code conducteur…)." },
        ["ni_ko"] = new() { Cat = ArchCategory.Fraud, Title = "S3 KO", Text = "Échec de consolidation (ex. hors période, aucun titre valable) → archivé, pas de suite automatique (un retry automatique via DynamoDB Streams, jusqu'à 3 tentatives, est documenté comme à venir mais pas encore implémenté)." },
        ["ni_relay"] = new() { Cat = ArchCategory.Integration, Title = "Relais S3 → SQS (sending)", Text = "Même mécanisme que côté réception, cette fois pour préparer l'envoi vers UD Manager." },
        ["ni_valsend"] = new() { Cat = ArchCategory.Integration, Title = "Lambda Valid.Sending", Text = "Envoie la validation consolidée à UD Manager. Succès → Out/OK, échec → Out/KO." },
        ["ni_udm"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Text = "La validation Nexum devient une UD comme une autre : dédoublonnée et consolidée avec le reste." },
        ["ni_topo_import"] = new() { Cat = ArchCategory.Integration, Title = "Import topologie (HASTUS)", Text = "Upload d'un fichier GTFS via le portail KubaPay (module BRIO) -- que la source soit interne (IHM) ou un fournisseur externe de topologie, le mécanisme d'import ne change pas. Configuration par société dans AppConfig (import-topology) : bucket S3 settingsdomain dédié, et un indicateur ItsProcessing qui, si la société utilise un SAEIV, copie aussi le fichier importé avec succès vers le S3 du SAEIV. Une fois importé avec succès, la topologie devient la nouvelle version appliquée -- qui régénère le kubacache." },
        ["ni_param_push"] = new() { Cat = ArchCategory.Integration, Title = "Envoi de Paramétrage", Text = "Second déclencheur de la régénération du kubacache (voir ci-contre), manuel ou automatique chaque matin à 3h en prod -- contrairement à une nouvelle version de topologie appliquée, qui ne régénère que la partie impactée, l'Envoi de Paramétrage régénère tout le cache." },
        ["ni_push_kubacache"] = new() { Cat = ArchCategory.Integration, Title = "Kubacache (régénération)", Text = "Régénéré à chaque nouvelle version appliquée (peu importe la société), ou lors d'un Envoi de Paramétrage (manuel, ou automatique tous les matins à 3h en prod). Un envoi de paramétrage régénère tout le cache ; une nouvelle version n'en régénère que la partie impactée. Techniquement, une step function (kubacache-Generator) charge dans ce cache Redis plusieurs catégories de données issues de la base SBI (topologie, tarifs, produits, dates, sociétés, paramètres/Settings -- voir SBI dans le détail KubaPay) : le kubacache est une traduction JSON du contenu de SBI, facile d'accès pour les systèmes AWS en aval. Confirmé par la state machine AWS : un indicateur (OnlyCompanySettings) peut limiter la régénération aux relations société/version et aux paramètres de société, sans repasser par les 4 catégories versionnées (topologie, tarifs, produits, dates) -- lequel des deux déclencheurs ci-dessus positionne cet indicateur n'est pas confirmé ici. Une fois terminé, un événement EventBridge (LaunchGtfsExportEventType) déclenche la StepFunction GtfsExport-Generator ci-contre." },
        ["ni_push_gtfsexport"] = new() { Cat = ArchCategory.Integration, Title = "StepFunction GtfsExport-Generator", Text = "Génère, à partir du kubacache, un fichier GTFS par version (topologie uniquement : sociétés/Agency, lignes/Routes, calendriers/Calendars+CalendarDates, arrêts/Stops, courses/Trips+StopTimes -- 7 Lambda indépendantes, une par élément, gtfsexport-Export-{} -- la gamme tarifaire est à part), puis une étape dédiée (GenerateArchive) assemble l'archive finale -- confirmé par la state machine AWS. Chaque étape partage le même Lambda d'erreur (gtfsexport-ErrorHandler), paramétré par son nom d'étape. Déposé dans S3 settingsdomain (Topology/ExportDataSuccess/Archives/...) ; seul le fichier de la version appliquée sera utilisé. Une fois l'archive générée, un événement EventBridge (LaunchNexumSynchronizationEventType) déclenche la StepFunction NexumIntegration-Generator ci-contre -- confirmé par la state machine AWS." },
        ["ni_push_generator"] = new() { Cat = ArchCategory.Integration, Title = "StepFunction NexumIntegration-Generator", Text = "Orchestre la synchronisation vers Nexum à partir du dernier fichier GTFS généré pour la version appliquée, en 4 lambdas indépendantes : topologie, zones, gamme tarifaire, débrayage. Envoie un rapport d'erreur à l'équipe uniquement en cas d'échec." },
        ["ni_push_gtfssync"] = new() { Cat = ArchCategory.Integration, Title = "Lambda GtfsSync-NexumIntegration", Text = "Envoie le fichier GTFS (topologie) à Nexum par appel API, qui l'importe comme KubaPay (courses, arrêts, lignes)." },
        ["ni_push_areasync"] = new() { Cat = ArchCategory.Integration, Title = "Lambda AreaSync-NexumIntegration", Text = "Synchronise les zones séparément de la GTFS standard, pour un meilleur contrôle de la multimodalité." },
        ["ni_push_faresync"] = new() { Cat = ArchCategory.Integration, Title = "Lambda FareSettingsUpdate-NexumIntegration", Text = "Lit dans le kubacache les produits à ajouter/mettre à jour, les mappe vers le modèle « productDefinition » de Nexum, et suit la correspondance dans la DynamoDB NexumIntegration-DataMapping (création si nouveau produit, mise à jour sinon)." },
        ["ni_push_disengagesync"] = new() { Cat = ArchCategory.Integration, Title = "Lambda DisengagementSync-NexumIntegration", Text = "Synchronise les dates de débrayage vers Nexum, puisque c'est Nexum qui gère la validation." },
        ["ni_push_nexum"] = new() { Cat = ArchCategory.Nexum, Title = "Nexum", Text = "Importe la topologie, les zones, la gamme tarifaire et les dates de débrayage reçus de NexumIntegration, afin de reproduire les comportements attendus côté CBT." },

        ["kp_financial"] = new() { Cat = ArchCategory.Integration, Title = "S3 financialdomain", DetailOptions = FinancialDetailOptions, Text = "Une fois l'UD consolidée distribuée par la Queue SNS, la branche Financial l'archive ici : dossier Order pour un achat de titre/média, dossier Validation pour l'usage sur un équipement embarqué, classés par année/mois/jour. Ce dépôt déclenche les événements métier du domaine Finance (order.received) et du domaine Contract (validation.received) -- voir ce dernier ci-dessous, et voir le détail (boutons ci-contre) pour les deux chaînes de traitement AWS confirmées par state machine, indépendantes l'une de l'autre malgré un nommage identique. Second chemin, sans UD Manager : pour les ventes Ferré, SDH notifie directement ce domaine par webhook à chaque vente finalisée (voir SDH ci-dessous)." },
        ["fv_s3"] = new() { Cat = ArchCategory.Source, Title = "S3 financialdomain/Validation", Text = "Même dépôt que ci-contre (voir le détail KubaPay) -- déclenche la chaîne de traitement confirmée par la state machine AWS « Validation »." },
        ["fv_validator"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda Financial-ValidationValidator", Text = "Première étape : valide l'UD. Une erreur métier (FinancialStepException) n'est jamais retentée -- elle part directement en échec, contrairement aux erreurs transitoires (Lambda : 6 tentatives ; autres : 4 tentatives)." },
        ["fv_integration"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda Financial-ValidationIntegrationOperation", Text = "Seconde étape, confirmée par la state machine AWS : l'opération d'intégration proprement dite (non détaillée plus avant ici)." },
        ["fv_eventsender"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda Financial-ValidationEventSender", Text = "Dernière étape : émet l'événement « validation.received » vers le WebHook (voir le détail KubaPay) une fois l'intégration réussie." },
        ["fv_webhook"] = new() { Cat = ArchCategory.Hub, Title = "WebHook", Detail = "kubapay", DetailSelect = "kp_webhook", Text = "Même WebHook que dans le détail KubaPay -- voir ce détail pour sa redistribution vers Titan, CCH et Compensation." },
        ["fv_err_validator"] = new() { Cat = ArchCategory.Fraud, Title = "Erreur (ValidatorError)", Text = "Confirmé par le code du Lambda : ce n'est pas du code dédié à cette étape, mais une instance paramétrée (variables d'environnement stepName=Validator, messageType=Validation) d'un unique Lambda générique partagé par les 6 étapes d'erreur Order/Validation. Relit le message en échec depuis S3, le déplace vers le bucket du domaine Financial (destinationBucket), supprime la source, puis échec final (Fail)." },
        ["fv_err_integration"] = new() { Cat = ArchCategory.Fraud, Title = "Erreur (IntegrationOperationError)", Text = "Même Lambda générique que ValidatorError (voir ce détail), simplement reparamétré (stepName=IntegrationOperation)." },
        ["fv_err_eventsender"] = new() { Cat = ArchCategory.Fraud, Title = "Erreur (EventSenderError)", Text = "Même Lambda générique que ValidatorError (voir ce détail), simplement reparamétré (stepName=EventSender)." },
        ["fo_s3"] = new() { Cat = ArchCategory.Source, Title = "S3 financialdomain/Order", Text = "Même dépôt que ci-contre (voir le détail KubaPay) -- déclenche une chaîne de traitement confirmée par sa propre state machine AWS, indépendante de celle de Validation malgré un nommage identique (Validator/IntegrationOperation/EventSender)." },
        ["fo_validator"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda Financial-OrderValidator", Text = "Première étape : valide l'UD. Même règle que côté Validation : une erreur métier (FinancialStepException) n'est jamais retentée, contrairement aux erreurs transitoires (Lambda : 6 tentatives ; autres : 4 tentatives)." },
        ["fo_integration"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda Financial-OrderIntegrationOperation", Text = "Seconde étape, confirmée par la state machine AWS : l'opération d'intégration proprement dite (non détaillée plus avant ici)." },
        ["fo_eventsender"] = new() { Cat = ArchCategory.Pipeline, Title = "Lambda Financial-OrderEventSender", Text = "Dernière étape : émet l'événement « order.received » vers le WebHook (voir le détail KubaPay) une fois l'intégration réussie." },
        ["fo_webhook"] = new() { Cat = ArchCategory.Hub, Title = "WebHook", Detail = "kubapay", DetailSelect = "kp_webhook", Text = "Même WebHook que dans le détail KubaPay -- voir ce détail pour sa redistribution vers Titan, CCH et Compensation." },
        ["fo_err_validator"] = new() { Cat = ArchCategory.Fraud, Title = "Erreur (ValidatorError)", Text = "Même Lambda générique que son équivalent Validation (voir le détail Financial/Validation, ValidatorError), reparamétré (stepName=Validator, messageType=Order) : relit le message en échec depuis S3, le déplace vers le bucket du domaine Financial, puis échec final (Fail)." },
        ["fo_err_integration"] = new() { Cat = ArchCategory.Fraud, Title = "Erreur (IntegrationOperationError)", Text = "Même Lambda générique, reparamétré (stepName=IntegrationOperation, messageType=Order)." },
        ["fo_err_eventsender"] = new() { Cat = ArchCategory.Fraud, Title = "Erreur (EventSenderError)", Text = "Même Lambda générique, reparamétré (stepName=EventSender, messageType=Order)." },
        ["kp_contract"] = new() { Cat = ArchCategory.Hub, Title = "Domaine Contract", Text = "Référentiel des droits à voyager : stocke les contrats, leur statut de distribution, et sert les actions média (la vue DAT l'interroge pour les siennes) -- côté TPV, confirmé par la table de fonctionnalités TPV KP 1.2 : API Customer pour la recherche/lecture/création/modification client (en complément d'un service local au TPV qui gère les champs billettique que l'API ne couvre pas), API Media pour la récupération du porteur d'une carte, son attribution et sa création. Dans le système en fonctionnement, un contrat n'est jamais créé directement via son API : c'est l'API Sales (création de panier, ajout produits, paiement, commande) qui s'en charge -- l'API Contract expose en plus, pour les embarqués, les listes de refus et les distributions en attente. Déjà le référentiel pour les contrats CB2D distribués, les validations (tous supports, tous canaux) et les taps Open Payment -- mais pour les autres types de contrats, il n'extrait encore que des bribes depuis les stats de vente/validation : les vrais référentiels sont ailleurs, voir SBI et SDH ci-dessous (Nexum pour l'ABT -- voir le détail NexumIntegration). Depuis une décision d'arbitrage récente, le domaine Finance s'y synchronise pour obtenir l'identifiant interne de contrat de chaque vente, plutôt que de le faire calculer par les logiciels de caisse eux-mêmes (jugé trop coûteux à déployer)." },
        ["kp_webhook"] = new() { Cat = ArchCategory.Hub, Title = "WebHook", Text = "Reçoit les événements métier (Finance : order.received ; Contract : validation.received, à terme distribution.received et StatusChanged ; Fraud : inspection.received à terme) et les redistribue aux abonnés listés dans la table Webhook-Subscription. Abonnés internes déjà en place : CCH, Titan, Compensation. D'autres abonnés externes à ce même WebHook sont prévus, avec abonnement authentifié par OAuth2 et chaque message signé (HMAC, en-tête X-Signature-Key). Les partenaires de billettique tierce ABT (M-Ticket, UBI...) passent eux par un composant séparé -- voir interopBroker ci-dessous." },
        ["kp_cch"] = new() { Cat = ArchCategory.Report, Title = "CCH", Detail = "cch", DetailSelect = "cch_aurora", Text = "Calcule la répartition des recettes entre bénéficiaires (règles par tenant : à la distribution, à l'usage/primo-validation, à la ligne de vente...) et, pour les paiements bancaires, la ventilation (versement réel) via eZyness (Banque Postale) -- les paiements numéraires ne sont eux que calculés, la redistribution restant manuelle côté client. Reçoit les événements de vente et de validation via WebHook, par l'intermédiaire de la Lambda CchIntegration -- voir le détail pour son propre compte AWS." },
        ["cch_aurora"] = new() { Cat = ArchCategory.Integration, Title = "Aurora PostgreSQL", Text = "Base de calcul propre à CCH (compte AWS CCH_Production), distincte de la base UD Manager et du kubacache. Reçoit les événements WebHook (vente, validation, paiement) et y calcule la répartition entre bénéficiaires. La réconciliation commande ↔ paiement bancaire s'appuie sur le RRN (Retrieval Reference Number), au format ContratBancaire_RRNOrigine (ex. 0006357_000001007454) -- pour l'eBoutique et M-Ticket, ce RRN d'origine est en hexadécimal et doit être converti en décimal." },
        ["cch_ezyness"] = new() { Cat = ArchCategory.Partner, Title = "eZyness (Banque Postale)", Text = "Partenaire bancaire qui héberge les comptes recevant les encaissements. Seuls les paiements bancaires (CB, OpenPaiement) y transitent et y sont ventilés (versement réel) ; les paiements numéraires n'y passent jamais. Même partenaire que pour le règlement final des taps EMV (Open Payment) via LittlePay. Les mouvements eZyness (encaissements carte, imputations, virements) sont récupérés côté CCH par lot chaque matin, jamais en temps réel -- un rapprochement du jour ne peut donc se vérifier qu'à partir du lendemain." },
        ["cch_glue"] = new() { Cat = ArchCategory.Integration, Title = "AWS Glue", Text = "Jobs ETL (cch_dimensions, cch_distributions_facts, cch_external_movements_sequences_facts, ezyness_fees...) qui chargent la répartition calculée dans Redshift, compte AWS de reporting séparé (Kubapay_Prod_Reporting)." },
        ["cch_redshift"] = new() { Cat = ArchCategory.Report, Title = "Redshift (reporting CCH)", Text = "Schéma cch_prod_reporting du cluster kp-prd-redshift-reporting -- confirmé partagé avec le schéma analytics d'Analytic et la base kubaview de KubaView (bases/schémas distincts, même cluster physique). Une partie des données CCH (schéma public) y arrive aussi par une intégration Zero-ETL directe, en plus de ce schéma alimenté par Glue." },
        ["cch_quicksight"] = new() { Cat = ArchCategory.Report, Title = "QuickSight (rapports CCH)", Text = "Tableaux de bord et jeux de données propres à CCH (répartition de recette par tenant, frais bancaires, transactions sans commande...), hébergés sur le compte QuickSight « kuba-reporting »." },
        ["kp_titan"] = new() { Cat = ArchCategory.KubaPay, Title = "Titan", DetailOptions = new List<ArchDetailOption> { new() { Label = "Règlement de PV en ligne", Detail = "fine_settlement" }, new() { Label = "Échanges fichiers Titan", Detail = "titan_files" } }, Text = "Deux rôles distincts : reçoit les ventes via WebHook (« Titan vente ») ; et sert d'interface fraude externe pour centraliser et valoriser les PV -- voir le cheminement PDC → Concentrateur → FLOW → S3 → Lambda ci-dessous. Titan n'est qu'un exemple : l'interface fraude est un composant backoffice externe interchangeable selon le projet (Oskar et Tigre en sont d'autres), et certains projets n'en utilisent aucune, se contentant d'exploiter les exports CSV manuellement (Excel, Sheet, outils maison...). Avec une interface, un PV doit être passé par elle (export puis réimport) avant de devenir réglable en billettique (TPV, eBoutique, DAT) ; sans interface, il est réglable dès son export, sans jamais être réimporté. Depuis l'itération CDK 2502, ce traitement est orchestré côté AWS (le composant historique « WS fraud » n'existe plus) ; flux couverts : exports Inspections / Fines / SettledFines, imports Fines / OffenderBase (base fraudeurs)." },
        ["kp_titan_pdc"] = new() { Cat = ArchCategory.Source, Title = "PDC", Text = "Portable de Contrôle (PAX en mode contrôle) : émet le PV lors d'un contrôle. Point de départ du cheminement fraude, distinct du flux UD classique (pas de passage par UD Manager ni WebHook)." },
        ["kp_titan_concentrateur"] = new() { Cat = ArchCategory.Integration, Title = "Concentrateur public", Text = "Relais SFTP public, pivot entre le monde externe (PDC, Titan) et l'écosystème AWS -- Titan n'a pas d'accès direct à AWS. Porte les 5 flux Titan dans les deux sens, sur un planning quotidien précis -- voir le détail PDC pour les horaires complets." },
        ["kp_titan_flow"] = new() { Cat = ArchCategory.Integration, Title = "Serveur FLOW", Text = "Zone tampon (FraudDomaineTemp) entre le Concentrateur public et S3, dans les deux sens -- collecte/injection côté import, récupération/publication côté export. Aucun traitement métier." },
        ["kp_titan_s3"] = new() { Cat = ArchCategory.Integration, Title = "S3 intégration", Text = "Dépôt des fichiers échangés avec Titan (ex. integration/export/fines, integration/import/offenders...), structuré par flux -- confirmé par l'AppConfig réel du projet. Pour les flux Fines/SettledFines/Inspections, la Lambda génère le CSV depuis la base Fraud (Aurora) ; le relais Concentrateur/FLOW ne fait que le transporter vers/depuis Titan -- voir le détail PDC." },
        ["kp_titan_lambda"] = new() { Cat = ArchCategory.Integration, Title = "Lambda FraudDomain-StartImportExport", Detail = "titan_files", Text = "Orchestre l'import/export des flux fraude vers/depuis Titan (exports Inspections/Fines/SettledFines, imports Fines/OffenderBase), configurés dans AWS AppConfig (profil fraud-importexport, un S3Path par flux). Depuis l'itération CDK 2502, ce traitement est entièrement côté AWS -- le composant historique « WS fraud » n'existe plus. Confirmé en détail par la spec fonctionnelle Titan Fraudes -- voir le détail : Inspections = Export Sessions de Contrôle, Fines = Export des PV (export) / Import PV à régler (import), SettledFines = Export Règlement PV, OffenderBase = Import BDD Fraudeurs. Deux mécanismes distincts, tous deux confirmés -- voir le détail PDC : le contenu Fines/SettledFines/Inspections est généré en lisant directement la base Fraud (Aurora) ; le fichier résultant est ensuite transporté vers/depuis Titan via le relais Concentrateur/FLOW/S3 ci-dessous, qui sert les 5 flux et pas seulement les images." },
        ["kp_sbi"] = new() { Cat = ArchCategory.Pipeline, Title = "SBI", Text = "Base centrale historique de KubaPay (legacy, pas un partenaire externe), sous Oracle -- référentiel des médias (table CRD), pour tous les types de support y compris NAM et la carte Modalis multimodale, et des contrats CBT routier (CSC). Les contrats sur support magnétique, papier ou BSC n'ont eux aucun référentiel, nulle part. Héberge aussi GUA (Gestion des Utilisateurs et des Accès, table T_UTILISATEURS) : les comptes et permissions du back-office Kuba, synchronisés vers Keycloak pour l'authentification mais toujours arbitrés depuis GUA, qui reste la source de vérité des droits. Une migration vers PostgreSQL (projet interne visant à sortir de la dépendance Oracle, budget validé fin 2025) est en préparation, pas encore réalisée. Certaines fonctions TPV legacy (reconstitution carte, vente/consultation VPC) y accèdent en direct depuis le TPV, via des composants locaux dédiés, sans passer par aucune API -- confirmé par la table de fonctionnalités TPV KP 1.2." },
        ["kp_sdh"] = new() { Cat = ArchCategory.Integration, Title = "SDH", DetailOptions = SdhDetailOptions, Text = "Sales Distribution Hub : plateforme API implémentant la spécification OSDM (Open Sales and Distribution Model), hébergée par Kuba sur un compte AWS dédié (udot) -- pas un partenaire externe. Deux bases : masterdata (contrats, catalogues, gares...) et distributions (dédiée au reporting). Référentiel des contrats CBT ferré, tous supports, hors Dispatch Scolaire (déjà porté par le domaine Contract lui-même). Live en production pour les ventes DAT Ferré (ex. NAM TER) : notifie directement le domaine Finance par webhook (abonnement FULL_BOOKING_FULFILLED) à chaque vente finalisée, sans passer par UD Manager. Le domaine Contract est prévu pour reprendre ce rôle à terme (PDLL / NAM), ainsi que celui de SBI pour le CBT routier CSC (BFC).\n\nOSDM : SDH suit le modèle OSDM (Open Sales and Distribution Model, v3.7), un standard du secteur du transport public visant à simplifier la réservation côté client et réduire la complexité/les coûts de distribution côté revendeurs/distributeurs/transporteurs. SDH en est un profil, pas une implémentation complète -- ne pas déduire une compatibilité totale du seul nom du modèle (ex. la réponse d'offre SDH n'a pas de tableau problems[], les réponses d'erreur SDH portent leur propre code et pointeurs). Rôles OSDM : Fare Provider (définit les tarifs et règles de combinaison, les fournit aux distributeurs), Distributor (combine les tarifs, gère les transactions de réservation, la sécurité des titres et l'après-vente), Retailer (vend les titres d'un ou plusieurs distributeurs aux clients)." },
        ["kp_compensation"] = new() { Cat = ArchCategory.KubaPay, Title = "Compensation", Text = "Abonné interne du WebHook, au même titre que CCH et Titan, via sa propre intégration API Gateway (CompensationIntegration) : s'abonne à order.received (endpoint /compensation/orders) et validation.received (endpoint /compensation/usages), avec filtrage possible par code produit. Calcule les sommes à reverser entre opérateurs/exploitants pour des rapports mensuels ; la seule documentation disponible sur le calcul lui-même (2017, VIX/eBrio) décrit une implémentation antérieure à cette intégration WebHook." },
        ["kp_interopbroker"] = new() { Cat = ArchCategory.Hub, Title = "interopBroker (interBob ABT)", Text = "Hub billettique dédié aux partenaires tiers de billettique ABT (M-Ticket, UBI...), séparé de ce WebHook interne : chaque partenaire notifie ses propres événements (vente, distribution, validation) via une API, et s'abonne en retour aux événements Kuba via son propre webhook. Ne fait aucune intégration de données -- ce qui transite ici n'alimente ni le reporting Kuba ni UD Manager." },
        ["kp_mticket"] = new() { Cat = ArchCategory.Partner, Title = "M-Ticket (MobeePass)", Detail = "mticket_purchase", Text = "Système billettique tiers indépendant, avec son propre moteur de vente/distribution/validation. Notifie l'interopBroker de ses actions pour que les dernières transactions apparaissent côté Kuba (fiche client), et se connecte directement à CCH pour la répartition des recettes -- sans passer par ce WebHook. Pour les billets code-barres vendus directement via l'API Sales de Kuba (plutôt que par son propre moteur), voir le détail : achat standard puis activation/consommation via une eTicket API dédiée." },
        ["kp_ubi"] = new() { Cat = ArchCategory.Partner, Title = "UBI", Text = "Autre système billettique tiers indépendant, fonctionnant comme M-Ticket vis-à-vis de l'interopBroker (ses propres ventes/distributions/validations, remontées pour la fiche client). Contrairement à MobeePass, UBI n'est pas connecté directement à CCH." },
        ["kp_export"] = new() { Cat = ArchCategory.Report, Title = "Export partenaire (flux CSV)", Detail = "kubapay_export", Text = "Permet à un tiers de récupérer les données produites par le système billettique à des fins de reporting : fichiers CSV versionnés, déposés quotidiennement dans un bucket S3 dédié (par tenant), par domaine (Client, Contrat-Média, Exploitation, Finance, Openpayment). Distinct du pipeline Analytic → Redshift → QuickSight (reporting interne Kuba) : ici, ce sont des fichiers plats bruts, par entité, à charge du partenaire de les exploiter. Sourcé depuis la documentation technique Stoplight (KubaPay data-flow) -- voir le détail." },
        ["kpe_client"] = new() { Cat = ArchCategory.Source, Title = "Client", Text = "Flux du domaine Client : Customer (fiche client, référentiel) et Profile (profil attribué au client, lien via internal_customer_id)." },
        ["kpe_contract"] = new() { Cat = ArchCategory.Source, Title = "Contrat-Média", Text = "Flux du domaine Contrat-Média : Contract, Media (distribution d'un contrat sur un média, lien media_serial_number), ContractUsage (validations, lien contract_serial_number) et ContractDistribution." },
        ["kpe_exploitation"] = new() { Cat = ArchCategory.Source, Title = "Exploitation", Text = "Flux du domaine Exploitation : User (agent), Session (lien internal_user_id), Validation localisée/nominative (lien internal_session_id), Inspection (contrôle), et des relevés de caisse agent (agent_account_statements)." },
        ["kpe_finance"] = new() { Cat = ArchCategory.Source, Title = "Finance", Text = "Flux du domaine Finance : Order, OrderedProduct, MeansOfPayment, Regularization (ventes) ; DirectDebitFile/Installment/Payment/Unpaid/UnpaidSettlement (prélèvement automatique) ; BankCardPaymentDetails (paiement bancaire)." },
        ["kpe_openpayment"] = new() { Cat = ArchCategory.Source, Title = "Openpayment", Detail = "openpayment_emv", Text = "Flux du tap EMV (Open Payment) : Device Transactions, Micropayment Device Transactions, Micropayments, Micropayment Adjustements, Authorisations, Settlements, Customer Funding Source. Voir le détail pour le modèle de données complet (ERD)." },
        ["op_devicetransactions"] = new() { Cat = ArchCategory.Source, Title = "devicetransactions", Text = "Transaction brute du tap EMV sur le device (eO). Clé : device_transaction_id. Porte aussi littlepay_transaction_id, qui la relie à micropaymentdevicetransactions." },
        ["op_micropaymentdevicetransactions"] = new() { Cat = ArchCategory.Source, Title = "micropaymentdevicetransactions", Text = "Table de liaison entre une devicetransactions (via littlepay_transaction_id) et le micropayments qui en résulte (via micropayment_id) -- un même micropayment pouvant regrouper plusieurs transactions device." },
        ["op_micropayments"] = new() { Cat = ArchCategory.Hub, Title = "micropayments", Text = "Micropaiement EMV : clé micropayment_id. Porte aggregation_id (regroupement vers authorisations/settlements) et funding_source_vault_id (vers le moyen de paiement du client, customerfundingsource)." },
        ["op_micropaymentadjustements"] = new() { Cat = ArchCategory.Source, Title = "micropaymentadjustements", Text = "Ajustement (correction) d'un micropayments existant, référencé par micropayment_id." },
        ["op_authorisations"] = new() { Cat = ArchCategory.Source, Title = "authorisations", Text = "Autorisation bancaire, rattachée à un regroupement de micropayments via aggregation_id." },
        ["op_customerfundingsource"] = new() { Cat = ArchCategory.Source, Title = "customerfundingsource", Text = "Moyen de paiement (source de financement) du client : référencé depuis micropayments par funding_source_vault_id, et relié à settlements par funding_source_id." },
        ["op_settlements"] = new() { Cat = ArchCategory.Source, Title = "settlements", Text = "Règlement bancaire (clé settlement_id), rattaché à la fois à une autorisation (aggregation_id) et à un moyen de paiement (funding_source_id)." },
        ["sdho_offers"] = new() { Cat = ArchCategory.Pipeline, Title = "Génération des offres", Text = "POST /offers : le retailer demande des offres de voyage ; SDH les génère et répond avec les offres et leurs « offer parts » (étape 1-2 du flux OSDM générique)." },
        ["sdho_booking"] = new() { Cat = ArchCategory.Pipeline, Title = "Création du booking", Detail = "sdh_booking_lifecycle", Text = "POST /bookings : le retailer crée un booking à partir des offres sélectionnées. SDH répond avec le booking, dont les parts sont au statut PREBOOKED -- voir le cycle de vie du booking part." },
        ["sdho_passenger"] = new() { Cat = ArchCategory.Pipeline, Title = "MAJ passager (optionnel)", Text = "PATCH /bookings/{id}/passengers/{passengerId} : met à jour les détails d'un passager sur le booking déjà créé. Étape optionnelle du flux OSDM générique." },
        ["sdho_purchaser"] = new() { Cat = ArchCategory.Pipeline, Title = "Ajout acheteur (optionnel)", Text = "PATCH /bookings/{id}/purchaser : ajoute les informations de l'acheteur (celui qui paie, pas forcément un passager). Étape optionnelle du flux OSDM générique." },
        ["sdho_payment"] = new() { Cat = ArchCategory.Pipeline, Title = "Ajout moyen de paiement", Text = "PATCH /bookings/{id} : ajoute le ou les moyens de paiement au booking, dernière étape avant la confirmation." },
        ["sdho_fulfillments"] = new() { Cat = ArchCategory.Hub, Title = "Confirmation & génération des titres", Detail = "sdh_booking_lifecycle", Text = "POST /bookings/{id}/fulfillments : confirme le booking et déclenche la génération des titres de transport. Les parts passent à FULFILLED directement sur les routes synchrones (non versionné, V1, V2), ou transitent par CONFIRMED en V3 (génération asynchrone) -- voir le cycle de vie du booking part." },
        ["sdhv3_offers"] = new() { Cat = ArchCategory.Pipeline, Title = "Offres (V3)", Text = "POST /v3/offers : génère les offres et leurs références associées. Première étape du cycle de vente V3 actuellement implémenté par SDH." },
        ["sdhv3_booking"] = new() { Cat = ArchCategory.Pipeline, Title = "Booking (V3)", Detail = "sdh_booking_lifecycle", Text = "POST /v3/bookings, avec les détails passager/acheteur inclus directement dans l'appel (contrairement au flux OSDM générique, qui les sépare en appels PATCH distincts). Répond avec l'enveloppe du booking et les identifiants générés." },
        ["sdhv3_payment"] = new() { Cat = ArchCategory.Pipeline, Title = "Moyens de paiement (V3)", Text = "PATCH /v3/bookings/{bookingId} avec usedPaymentMethods : ajoute les moyens de paiement utilisés, répond avec le booking mis à jour." },
        ["sdhv3_fulfillments"] = new() { Cat = ArchCategory.Hub, Title = "Fulfillments (V3, async)", Detail = "sdh_booking_lifecycle", Text = "POST /v3/bookings/{bookingId}/fulfillments : déclenche la génération des titres. Répond 202 (accepté) avec la collection de fulfillments -- la génération des documents est asynchrone en V3, d'où le statut intermédiaire CONFIRMED avant FULFILLED." },
        ["sdhv3_update"] = new() { Cat = ArchCategory.Report, Title = "MAJ des fulfillments (V3)", Text = "PATCH fulfillments avec fulfillmentUpdates : le client récupère (ou SDH notifie) l'avancement de la génération asynchrone. Répond 200 avec la collection traitée, une fois les documents générés." },
        ["sdhl_prebooked"] = new() { Cat = ArchCategory.Pipeline, Title = "PREBOOKED", Text = "Statut initial d'un booking part juste après sa création (POST /bookings). Une création peut toujours renvoyer des admissions PREBOOKED." },
        ["sdhl_cancelled"] = new() { Cat = ArchCategory.Fraud, Title = "CANCELLED", Text = "Le booking a été annulé avant confirmation -- état terminal." },
        ["sdhl_confirmed"] = new() { Cat = ArchCategory.Pipeline, Title = "CONFIRMED", Text = "État intermédiaire propre à la route V3 : la génération des documents étant asynchrone, CONFIRMED signale que la demande de fulfillment a été acceptée, avant que la génération ne se termine (→ FULFILLED)." },
        ["sdhl_fulfilled"] = new() { Cat = ArchCategory.Hub, Title = "FULFILLED", Detail = "sdh_refund_flow", Text = "Les titres de transport sont générés et disponibles. Sur les routes synchrones (non versionné, V1, V2), on y arrive directement depuis PREBOOKED ; en V3, en passant par CONFIRMED. Le statut du booking part et celui du fulfillment décrivent des ressources différentes : mieux vaut inspecter l'état courant et les documents que d'exiger la visibilité de chaque transition intermédiaire." },
        ["sdhl_refunded"] = new() { Cat = ArchCategory.Report, Title = "REFUNDED", Text = "Le remboursement a été confirmé -- voir le flux après-vente pour le détail (proposition puis confirmation du remboursement)." },
        ["sdhr_propose"] = new() { Cat = ArchCategory.Pipeline, Title = "Proposition de remboursement", Text = "POST /bookings/{id}/refund-offers : SDH calcule le montant remboursable et répond avec une Refund Offer au statut PROPOSED. La transition de la ressource SDH et le règlement financier externe sont deux choses distinctes -- proposer n'est pas rembourser." },
        ["sdhr_confirm"] = new() { Cat = ArchCategory.Report, Title = "Confirmation du remboursement", Text = "PATCH /bookings/{id}/refund-offers/{refundId} : confirme l'offre de remboursement proposée, qui passe au statut CONFIRMED. Les routes de cancellation dégradées (cancel-fulfillments offers) sont spécifiques à une version (non versionné, V1, V2) et peuvent être bloquées une fois le booking acquitté -- ne pas mélanger la complétion V3 normale avec une route de cancellation V3 supposée : le service de fulfillment ne la publie pas." },
        ["kpe_generation"] = new() { Cat = ArchCategory.Hub, Title = "Génération quotidienne", Text = "Par flux, à une heure paramétrable : fichier CSV avec en-tête (séparateur « ; », UTF-8, saut de ligne LF), nommé <tenant>_<flux>_v<version>_<seq>_<date>.csv. Limité à 50 Mo ou 100 000 lignes (au-delà, plusieurs fichiers numérotés). Deux modes selon ce que permet le flux : complet (le dossier est vidé puis rechargé en entier) ou différentiel/incrémental (nouveautés depuis le dernier export -- date de modification pour un référentiel, date d'intégration pour du transactionnel). En cas d'échec, un rejeu est possible : la numérotation reprend alors après le dernier fichier généré. Alimenté par l'ensemble du système billettique -- aucun composant source unique n'est confirmé ici pour chaque domaine." },
        ["kpe_s3"] = new() { Cat = ArchCategory.Integration, Title = "S3 partenaire", Text = "Bucket S3 dédié au partenaire, par tenant_id. Fichiers conservés 30 jours. Pas de cloisonnement par société billettique : à la charge du partenaire." },
        ["kpe_partner"] = new() { Cat = ArchCategory.Partner, Title = "Partenaire", Text = "Importe les fichiers à sa discrétion (peut ignorer certains flux). Responsable de l'ordre d'intégration -- par numéro de séquence croissant dans le nom du fichier -- et donc de la cohérence des données qui en résulte." },
        ["fs_with_interface"] = new() { Cat = ArchCategory.Pipeline, Title = "Avec interface fraude", Text = "Si le projet utilise une interface fraude (Titan, ou un autre backoffice externe comme Oskar ou Tigre), le PV doit d'abord être exporté puis réimporté via elle avant de devenir réglable en billettique (TPV, eBoutique, DAT) -- voir le détail KubaPay, carte Titan. Confirmé en base par le statut fine_settlement_status : 3 (NoSettlementToRequest) tant que le PV n'a pas été réimporté, puis 1 (Pending, réglable) une fois réimporté." },
        ["fs_without_interface"] = new() { Cat = ArchCategory.Pipeline, Title = "Sans interface fraude", Text = "Si le projet n'utilise aucune interface fraude (exploitation manuelle des exports CSV), le PV est réglable dès son export, sans jamais être réimporté. Confirmé en base par le statut fine_settlement_status : passe directement à 1 (Pending, réglable) après l'export." },
        ["tf_kuba"] = new() { Cat = ArchCategory.Source, Title = "Système billettique", Text = "Échange avec Titan Fraudes par fichiers CSV sur un partage réseau ([partage billettique]\\export|import\\Titan\\...). Fournit aussi un référentiel d'adresses et, en option, une base client au PDC -- deux flux indépendants de Titan." },
        ["tf_titan"] = new() { Cat = ArchCategory.Partner, Title = "Titan Fraudes", Text = "Logiciel tiers qui centralise le suivi des fraudeurs et des PV. Les conditions d'export côté Titan (fréquence, contenu) sont gérées par l'outil lui-même." },
        ["tf_pdc"] = new() { Cat = ArchCategory.Integration, Title = "PDC", Text = "Reçoit un référentiel d'adresses (aide à la saisie) et, en option, une base client chiffrée (auto-supprimée après 24h) pour pré-remplir la fiche lors d'un PV -- deux flux indépendants de l'échange avec Titan. Confirmé par une page Confluence (2026) : l'export de la base client reste encore sur l'ancien système MIEG, pas encore migré vers la Lambda AWS." },
        ["fs_eboutique"] = new() { Cat = ArchCategory.Source, Title = "eBoutique", Text = "Le client saisit le produit « amende », sa date de naissance et le numéro du PV qu'il souhaite régler en ligne." },
        ["fs_fraudapi"] = new() { Cat = ArchCategory.Integration, Title = "Fraud API", Text = "Recherche le PV par numéro, date de naissance et identifiant de société (Get fines). Renvoie le ou les PV trouvés, chacun avec son fineId -- un PV n'est trouvable ici qu'une fois rendu réglable en billettique par l'interface fraude (Titan ou équivalent, voir le détail KubaPay)." },
        ["fs_notfound"] = new() { Cat = ArchCategory.Fraud, Title = "Aucun PV trouvé", Text = "Aucun PV ne correspond aux critères saisis -- message d'erreur côté eBoutique." },
        ["fs_multiple"] = new() { Cat = ArchCategory.Fraud, Title = "Plusieurs PV trouvés", Text = "Plusieurs PV correspondent aux critères saisis : ce cas n'est pas réglable en ligne." },
        ["fs_found"] = new() { Cat = ArchCategory.Pipeline, Title = "Un PV trouvé", Text = "Un seul PV correspond : son identifiant (fineId) et son montant sont renvoyés, ce qui permet de poursuivre vers le paiement." },
        ["fs_products"] = new() { Cat = ArchCategory.Pipeline, Title = "Sale API — Produits", Text = "Liste les produits vendables (GET Products, sellable=true) ; le client choisit un produit de type FinePayment appartenant à la même société que le PV (controleLineCompany). Si aucun produit de ce type n'existe pour cette société, le règlement en ligne n'est pas possible." },
        ["fs_saleflow"] = new() { Cat = ArchCategory.Hub, Title = "Flux Sale API", Detail = "api_sales_internal", DetailSelect = "as_produits", Text = "Réutilise le flux standard de vente (panier → checkout → paiement → commande, voir le détail API Sales), avec un produit du panier portant une donnée spécifique (specificData=fineSettlement) reliée au fineId du PV à régler." },
        ["sdd_directdebit"] = new() { Cat = ArchCategory.Pipeline, Title = "Paiement DirectDebit", Text = "Pour un produit postpayé, crée un paiement de type DirectDebit sur un item précis du panier (POST Payments : DirectDebit, OC, payer, Item id). Un identifiant de paiement est retourné." },
        ["sdd_mandate"] = new() { Cat = ArchCategory.Pipeline, Title = "Mandat SEPA", Text = "Génère le mandat de prélèvement SEPA associé au paiement DirectDebit (POST Payments/{paymentId}/SepaMandate), renvoyé au client." },
        ["sdd_signature"] = new() { Cat = ArchCategory.Pipeline, Title = "Signature du mandat", Text = "Le mandat est affiché et imprimé côté eBoutique, puis une signature est demandée au client." },
        ["sdd_upload"] = new() { Cat = ArchCategory.Pipeline, Title = "Upload signature manuscrite", Text = "Cas d'une signature manuscrite : le document signé, scanné, est envoyé (POST Payments/{paymentId}/Documents, label « SEPA mandate »)." },
        ["sdd_sign"] = new() { Cat = ArchCategory.Pipeline, Title = "Confirmation de signature", Text = "Confirme la signature du mandat (POST Payments/{paymentId}/SepaMandate/Sign)." },
        ["sdd_immediate"] = new() { Cat = ArchCategory.Pipeline, Title = "Paiement immédiat (optionnel)", Text = "Si une partie du montant doit être payée immédiatement (ex. acompte par carte bancaire), un second paiement est créé (POST Payments : bank card, price, payer), en complément du prélèvement SEPA." },
        ["sdd_commande"] = new() { Cat = ArchCategory.Hub, Title = "Commande", Detail = "api_sales_internal", DetailSelect = "as_commande", Text = "Dernière étape, commune au flux de vente standard (POST Checkouts/Orders) -- voir le détail API Sales." },
        ["mt_app"] = new() { Cat = ArchCategory.Source, Title = "Application mobile (MobeePass)", Text = "Achète un billet code-barres via le flux Sale API standard (GET Products filtré media-type=Barcode)." },
        ["mt_saleflow"] = new() { Cat = ArchCategory.Hub, Title = "Flux Sale API", Detail = "api_sales_internal", DetailSelect = "as_produits", Text = "Réutilise le flux standard de vente (voir le détail API Sales), avec un produit de type Barcode. La commande (POST Checkouts/Orders) renvoie, en plus de l'Order id, les barcode ids du ou des billets achetés." },
        ["mt_wallet"] = new() { Cat = ArchCategory.Pipeline, Title = "Portefeuille de codes-barres", Text = "L'application stocke le ou les barcode ids reçus dans son portefeuille local, en attendant que l'utilisateur veuille consommer le billet." },
        ["mt_activation"] = new() { Cat = ArchCategory.Pipeline, Title = "Activation du billet", Text = "Quand l'utilisateur veut consommer son billet, l'application l'active (POST Barcode/Barcodes/{id}/Activation), qui renvoie la date de fin de validité et un booléen consumed." },
        ["mt_eticket"] = new() { Cat = ArchCategory.Integration, Title = "eTicket API", Text = "Relit les données du code-barres (GET Barcode/Barcodes/{id}), selon ce qu'indiquait le booléen consumed renvoyé par l'activation." },
        ["mt_display"] = new() { Cat = ArchCategory.Pipeline, Title = "Affichage du billet", Text = "Stocke le code-barres côté application (ou compte utilisateur) et l'affiche à l'écran pour présentation au contrôle." },

        ["an_firehose"] = new() { Cat = ArchCategory.Integration, Title = "Kinesis Firehose", Text = "Un flux par type d'UD (Service, Stop, Validation, Inspection, Order...), alimenté en continu depuis l'archive UD Manager. Convertit les données en Parquet et les dépose sur S3." },
        ["an_s3"] = new() { Cat = ArchCategory.Integration, Title = "S3 (fichiers Parquet)", Text = "Fichiers Parquet déposés par tenant. Un job Glue distinct (« Jobs Glue JSON to Redshift ») existe aussi pour des fichiers JSON, pour d'autres cas d'intégration." },
        ["an_cgm"] = new() { Cat = ArchCategory.Report, Title = "T_SOCIETE_VISU", Text = "Droits de visualisation CGM (une société peut voir les données d'une autre société) et des lignes déléguées. Intégrés dans Redshift via les jobs Glue ; chaque société habilitée obtient une entité company_visualise (ex. OrleansProd_12) utilisée pour le cloisonnement des rapports." },
        ["an_glue"] = new() { Cat = ArchCategory.Integration, Title = "AWS Glue", Text = "Jobs « parquet » (blocs ETL parquet2redshift_domain et parquet2redshift_order_domain) : chargent les fichiers Parquet et les données de cloisonnement dans Redshift. Rejouable sans créer de doublon (réintégration manuelle possible via une GitHub Action)." },
        ["an_redshift"] = new() { Cat = ArchCategory.Report, Title = "Redshift — schéma analytics", Text = "Cluster <env>-redshift-reporting, schéma analytics, alimenté quotidiennement à J+1. Le même cluster physique héberge aussi CCH (base cch, schémas cch et public) et KubaView (base kubaview, voir ci-dessous) -- des bases distinctes sur un même cluster, pas des clusters séparés." },
        ["an_quicksight"] = new() { Cat = ArchCategory.Report, Title = "QuickSight", Text = "Catalogue de tableaux de bord standards (ventes, fréquentation, contrôles, ABT, rapports quotidiens, visualisation...), qui s'étoffe à chaque version -- plus d'une vingtaine aujourd'hui -- hébergés en eu-west-3. Comptes mutualisés (Multi, ex. kuba-reporting) ou dédiés à un projet (Single, ex. oise-prod pour l'Oise). Déclinés par pays (France : fuseau Europe/Paris, € ; Sénégal : fuseau Africa/Dakar, XOF/Franc CFA) et par fonctionnalité du projet (ex. « Flux de voyageurs » pour les portillons, « Suivi des validations ABT »)." },
        ["an_kubaview_etl"] = new() { Cat = ArchCategory.Integration, Title = "KubaView.ETL (intégration Zero-ETL)", Text = "Alimente KubaView sans job ETL classique : une intégration Zero-ETL réplique directement les données sources dans Redshift. Pipeline totalement indépendant de celui d'Analytic ci-dessus (pas de Kinesis Firehose ni de jobs Glue parquet2redshift)." },
        ["an_kubaview_redshift"] = new() { Cat = ArchCategory.Report, Title = "Redshift — base kubaview", Text = "Même cluster physique <env>-redshift-reporting qu'Analytic et CCH, mais une base dédiée (kubaview, schéma reporting) -- pas un cluster séparé. Une seconde base, kubaview_reporting, expose en plus des tables miroir en lecture directe aux clients qui le souhaitent, au-delà du seul accès QuickSight." },
        ["an_kubaview_quicksight"] = new() { Cat = ArchCategory.Report, Title = "QuickSight — KubaView", Text = "Rapports sur mesure, construits au cas par cas sur devis, sans catalogue standard contrairement à Analytic. Accès cloisonné par projet, rôle READER (consultation) ou AUTHOR (création/personnalisation, ex. Rouen) -- un accès Analytics ne donne pas accès à KubaView." },

        ["sil_bulk"] = new() { Cat = ArchCategory.Pipeline, Title = "Bulk", Text = "Télécharge les fichiers XML extraits par UD Manager (datalake/ExtractionXML), puis insère leur contenu dans les 7 tables T_SILR1. Succès → ArchiveFolder, échec → ErrorFolder. Pour les UD de vente/validation/contrôle, tout vient de UD Manager : plus rien n'arrive directement de Prepare+." },
        ["sil_service"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_SERVICE", Text = "Données brutes de fin de service (début/fin, véhicule, agent). Alimente la reconstruction de la session." },
        ["sil_stop"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_STOP", Text = "Données brutes des passages aux arrêts. Alimente la session, l'arrêt et la mission." },
        ["sil_validation"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_VALIDATION", Text = "Données brutes des validations. Alimente la transaction, la session, la mission et l'arrêt." },
        ["sil_inspection"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_INSPECTION", Text = "Données brutes des contrôles. Alimente la session, le contrôle et la localisation." },
        ["sil_order"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_ORDER", Text = "Données brutes des commandes (ventes), sans le détail des articles ni des paiements. Alimente la facture, la localisation VAS et la session." },
        ["sil_order_item"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_ORDER_ITEM", Text = "Données brutes des articles d'une commande. Alimente la ligne de facture, la facture et la localisation VAS." },
        ["sil_order_payment"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_ORDER_PAYMENT", Text = "Données brutes des paiements d'une commande. Alimente le détail du montant, la facture et la localisation VAS." },

        ["sil2_session"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_SESSION", Text = "Table tampon de la session, reconstruite à partir de Service, Stop, Validation, Inspection et Order (5 sources)." },
        ["sil2_mission"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_MISSION", Text = "Reconstruite à partir de Stop et Validation." },
        ["sil2_arret"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_ARRET", Text = "Reconstruite à partir de Stop et Validation." },
        ["sil2_transaction"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_TRANSACTION", Text = "Reconstruite à partir de Validation." },
        ["sil2_localisation"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_LOCALISATION", Text = "Reconstruite à partir de Inspection." },
        ["sil2_controle"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_CONTROLE", Text = "Reconstruite à partir de Inspection." },
        ["sil2_facture"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_FACTURE", Text = "Reconstruite à partir de Order, Order Item et Order Payment." },
        ["sil2_ligne_facture"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_LIGNE_FACTURE", Text = "Reconstruite à partir de Order Item." },
        ["sil2_detail_montant"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_DETAIL_MONTANT", Text = "Reconstruite à partir de Order Payment." },
        ["sil2_localisation_vas"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILR_LOCALISATION_VAS", Text = "Reconstruite à partir de Order, Order Item et Order Payment." },

        ["sila_session"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_SESSION", Text = "Version validée de la session, prête pour la table finale." },
        ["sila_mission"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_MISSION", Text = "Version validée de la mission, prête pour la table finale." },
        ["sila_arret"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_ARRET", Text = "Version validée de l'arrêt, prête pour la table finale." },
        ["sila_transaction"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_TRANSACTION", Text = "Version validée de la transaction, prête pour la table finale." },
        ["sila_transaction_delo"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_TRANSACTION_DELO", Text = "Seconde vue de la transaction (délocalisée), issue de la même source que T_SILA_TRANSACTION." },
        ["sila_localisation"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_LOCALISATION", Text = "Version validée de la localisation, prête pour la table finale." },
        ["sila_controle"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_CONTROLE", Text = "Version validée du contrôle, prête pour la table finale." },
        ["sila_facture"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_FACTURE", Text = "Version validée de la facture, prête pour la table finale." },
        ["sila_ligne_facture"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_LIGNE_FACTURE", Text = "Version validée de la ligne de facture, prête pour la table finale." },
        ["sila_detail_montant"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_DETAIL_MONTANT", Text = "Version validée du détail de montant, prête pour la table finale." },
        ["sila_localisation_vas"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SILA_LOCALISATION_VAS", Text = "Version validée de la localisation VAS, prête pour la table finale." },

        ["lgt_session"] = new() { Cat = ArchCategory.Pipeline, Title = "T_SESSION", Text = "Session complète et unique, visible dans KubaPay." },
        ["lgt_mission"] = new() { Cat = ArchCategory.Pipeline, Title = "T_MISSION", Text = "Mission complète, visible dans KubaPay." },
        ["lgt_arret"] = new() { Cat = ArchCategory.Pipeline, Title = "T_ARRET", Text = "Arrêt complet, visible dans KubaPay." },
        ["lgt_transaction"] = new() { Cat = ArchCategory.Pipeline, Title = "T_TRANSACTION", Text = "Transaction complète, visible dans KubaPay." },
        ["lgt_transaction_delo"] = new() { Cat = ArchCategory.Pipeline, Title = "T_TRANSACTION_DELO", Text = "Transaction délocalisée, visible dans KubaPay." },
        ["lgt_localisation"] = new() { Cat = ArchCategory.Pipeline, Title = "T_LOCALISATION", Text = "Localisation complète, visible dans KubaPay." },
        ["lgt_controle"] = new() { Cat = ArchCategory.Pipeline, Title = "T_CONTROLE", Text = "Contrôle complet, visible dans KubaPay." },
        ["lgt_facture"] = new() { Cat = ArchCategory.Pipeline, Title = "T_FACTURE", Text = "Facture complète, visible dans KubaPay." },
        ["lgt_ligne_facture"] = new() { Cat = ArchCategory.Pipeline, Title = "T_LIGNE_FACTURE", Text = "Ligne de facture complète, visible dans KubaPay." },
        ["lgt_detail_montant"] = new() { Cat = ArchCategory.Pipeline, Title = "T_DETAIL_MONTANT", Text = "Détail de montant complet, visible dans KubaPay." },
        ["lgt_localisation_vas"] = new() { Cat = ArchCategory.Pipeline, Title = "T_LOCALISATION_VAS", Text = "Localisation VAS complète, visible dans KubaPay." },

        ["eo_embarque"] = new() { Cat = ArchCategory.Source, Title = "Équipement EMV (eO)", Text = "Équipement embarqué en mode EMV -- une des 4 familles de terminaux aux côtés de PAX/EMB/TPV. Le voyageur y fait son tap par carte bancaire sans contact (Open Payment / cEMV). Contrainte forte : répondre en moins de 500ms pour ne pas bloquer l'embarquement -- impossible d'interroger la banque en synchrone à cet instant. L'équipement se limite donc à un contrôle local (liste noire de BIN, format de la carte) puis envoie le tap de façon asynchrone à LittlePay pour le traitement réel du paiement -- c'est pourquoi le tap part d'abord directement vers LittlePay, pas vers UD Manager." },
        ["eo_littlepay"] = new() { Cat = ArchCategory.Partner, Title = "LittlePay", Text = "Partenaire externe qui gère le paiement et la tokenisation de la carte bancaire (Open Payment / cEMV). Reçoit le tap directement depuis l'équipement, puis notifie Kuba par webhook (« transaction_received ») une fois le tap reçu. En retour, Kuba lui renvoie le tap valorisé (tarif calculé) pour le débit réel de la carte. Le règlement bancaire final transite ensuite par eZyness (La Banque Postale), comme pour les paiements CB côté CCH." },
        ["eo_ksi_in"] = new() { Cat = ArchCategory.Integration, Title = "KSI — in", Text = "KSI = Kuba SMO Interface, côté entrant : API Gateway REST filtrée pour n'accepter que LittlePay, qui vérifie la signature HMAC-SHA256 du webhook (clé secrète par souscription) avant de déposer le tap en SQS. Tâche ECS dédiée (ksi-in) ; un double de test « LittlePay Fake » existe pour les environnements hors prod." },
        ["eo_sqs_in"] = new() { Cat = ArchCategory.Integration, Title = "SQS entrée", Text = "File d'attente d'entrée vers eO (observée en prod sous des noms comme *-eo-in ; le nommage par défaut du CDK est <projet>-<env>-ksi-in)." },
        ["eo_core"] = new() { Cat = ArchCategory.Hub, Title = "eO", Detail = "eo_internal", Text = "Services Windows eO (historiquement on-premise/EC2) : un service consomme la file d'entrée, puis enrichissement et validation du tap (Enrich & Validate), construction du voyage à partir des tap on/off (Journey Construction), et calcul tarifaire depuis la grille Origine/Destination. Une temporisation (« latetap », 4h par défaut) retient un tap en attente de son tap de clôture avant de considérer le voyage complet." },
        ["eo_sqs_out"] = new() { Cat = ArchCategory.Integration, Title = "SQS sortie", Text = "File d'attente de sortie depuis eO (observée en prod sous des noms comme *-eo-out), alimentée une fois le tap valorisé." },
        ["eo_ksi_out"] = new() { Cat = ArchCategory.Integration, Title = "KSI — out", Text = "KSI, côté sortant : tâche ECS dédiée (ksi-out) qui envoie le tap valorisé à LittlePay par appel HTTPS." },
        ["eo_error"] = new() { Cat = ArchCategory.Fraud, Title = "SQS erreur", Text = "Tap non traité : signature HMAC invalide côté entrée, ou échec de traitement côté eO (files *-eo-error / *-ksi-error selon l'environnement). Une Lambda de rejeu existe pour relancer les erreurs de cette file." },
        ["eo_udm"] = new() { Cat = ArchCategory.Hub, Title = "UD Manager", Text = "Comme Nexum, eO envoie aussi sa propre UD (validation) vers UD Manager, par le même point d'entrée privé (DataIntegrationPrivate-API) -- pour que le trajet apparaisse dans Analytic et les autres pipelines, en plus de son traitement tarifaire via LittlePay." },
        ["eoi_queuein"] = new() { Cat = ArchCategory.Integration, Title = "QueueService In", Text = "Service Windows (serveur applicatif EOTASKS) qui dépile la SQS d'entrée (voir le détail EMV, « SQS entrée ») et transmet chaque TokenizedTap à Enrich & Validate." },
        ["eoi_er"] = new() { Cat = ArchCategory.Hub, Title = "Enrich & Validate (ER)", Text = "Service Windows (EOTASKS) qui valide et enrichit le tap. Un échec définitif (retries épuisés) part vers une file RabbitMQ de récupération plutôt que vers la SQS d'erreur du KSI -- celle-ci ne couvre que les échecs côté entrée (signature HMAC). Lit sa configuration (dont le délai de LateTap) dans la base Authority." },
        ["eoi_rabbitmq"] = new() { Cat = ArchCategory.Fraud, Title = "RabbitMQ (file de récupération)", Text = "File de récupération des taps en échec d'enrichissement/validation, journalisée dans la table RabbitMQ_MessageLogs de la base Authority -- distincte de la SQS d'erreur du KSI, qui ne couvre que l'entrée (signature HMAC invalide)." },
        ["eoi_jc"] = new() { Cat = ArchCategory.Hub, Title = "Journey Construction (JC)", Text = "Service Windows (EOTASKS) qui apparie les taps on/off pour construire le voyage (TapMatching). Une temporisation (LateTap, 4h par défaut, paramétrable via tr_setting_value) retient un tap en attente de son tap de clôture avant de considérer le voyage complet et de déclencher le calcul tarifaire." },
        ["eoi_fare"] = new() { Cat = ArchCategory.Pipeline, Title = "Calcul tarifaire", Text = "Une fois le voyage complet (tap de clôture reçu ou délai LateTap expiré), calcule le tarif à partir de la grille Origine/Destination lue dans ebriodb, puis transmet le tap valorisé à la file de sortie." },
        ["eoi_authority"] = new() { Cat = ArchCategory.Report, Title = "Authority (SQL Server)", Text = "Base de travail d'eO (serveur emdb1) : table Tap (les validations EMV), table tr_setting_value (paramétrage, dont le délai de LateTap), et RabbitMQ_MessageLogs (journal des échecs d'enrichissement). Utilisée par Enrich & Validate et Journey Construction." },
        ["eoi_ebriodb"] = new() { Cat = ArchCategory.Report, Title = "ebriodb", Text = "Base brio partagée (pas Authority) hébergeant la grille tarifaire Origine/Destination, lue par le calcul tarifaire une fois le voyage complet." },
        ["eoi_queueout"] = new() { Cat = ArchCategory.Integration, Title = "QueueService Out", Text = "Service Windows (EOTASKS) qui empile le tap valorisé sur la SQS de sortie (voir le détail EMV, « SQS sortie »), à destination du KSI puis de LittlePay." },

        ["dat_s3_config"] = new() { Cat = ArchCategory.Integration, Title = "S3 devices-project-config", Text = "Bucket S3 dédié à la configuration par DAT, déjà référencé depuis la vue Terminaux. Au démarrage, Kuba.Tvm.Settings.Api y récupère sa configuration (identifiants multi-tenant posés à l'installation) et la met en cache local sur D:\\Kubapay\\All -- les fichiers locaux priment sur le distant, donc il faut d'abord les supprimer pour forcer la prise en compte d'une mise à jour." },
        ["dat_settings_api"] = new() { Cat = ArchCategory.Integration, Title = "Kuba.Tvm.Settings.Api (local)", Text = "Service Windows local, lancé en premier par le script de démarrage Sigma. Fournit à la webapp (Kuba.Tvm.Front) un token et une clé API par simple appel sans paramètre -- les identifiants viennent de la configuration S3 récupérée au démarrage." },
        ["dat_front"] = new() { Cat = ArchCategory.Hub, Title = "Kuba.Tvm.Front (Chromium + webapp Angular)", Text = "Service Windows local lancé en dernier par le script de démarrage Sigma : affiche en plein écran (Chromium) la webapp Angular hébergée dans le cloud (bucket S3 kpm-<env>-tvm-sigma). La webapp récupère son token et sa clé API auprès de Settings.Api, puis appelle les API Sale/Device standard de Kuba comme n'importe quel autre équipement. Reçoit aussi les événements de Device.Api par SignalR (ex. tap ou retrait de carte)." },
        ["dat_sale_api"] = new() { Cat = ArchCategory.Hub, Title = "Kuba API Sale (CreateOrder)", Detail = "dat_distribution", Text = "API de vente standard, identique à celle des autres équipements. À la validation (CreateOrder), distribue immédiatement le produit ABT et génère le contenu logique du ticket, transmis en retour à la webapp pour impression (via Device.Api) -- voir le détail pour la distribution complète (API Distribution), y compris l'écriture de carte Calypso pour un produit de transport." },
        ["dat_device_api"] = new() { Cat = ArchCategory.Integration, Title = "Kuba.Tvm.Device.Api (local)", Text = "Service Windows local, lancé en second par le script de démarrage Sigma. Pilote directement le lecteur de carte sans contact, y compris l'écriture (voir le détail API Sale pour le cycle complet de distribution) ; pilote le reste (imprimante de ticket, terminal de paiement, distributeur CCS, bouton d'accessibilité) via le SDK Sigma." },
        ["dat_peripherals"] = new() { Cat = ArchCategory.Source, Title = "Périphériques", Text = "Lecteur de carte sans contact (piloté directement par Device.Api) et reste du matériel du DAT (imprimante, TPE, distributeur CCS, bouton d'accessibilité), piloté via le SDK Sigma." },
        ["dd_card"] = new() { Cat = ArchCategory.Source, Title = "Présentation de la carte", Text = "Le lecteur sans contact détecte la carte (évènement « Card inserted »), puis le TVM Software lit son contenu média (Get Media Content)." },
        ["dd_context"] = new() { Cat = ArchCategory.Pipeline, Title = "Création du contexte", Text = "Crée un contexte de vente à partir du contenu média lu sur la carte (CreateContext(MediaContent)), qui renvoie un ContextId utilisé pour tout le cycle de vente qui suit." },
        ["dd_salecycle"] = new() { Cat = ArchCategory.Hub, Title = "Cycle de vente habituel", Text = "Le cycle de vente standard (même API Sale que les autres canaux) se déroule avec ce ContextId jusqu'à la validation, qui crée la commande (CreateOrder) et renvoie l'OrderId." },
        ["dd_getdistributions"] = new() { Cat = ArchCategory.Integration, Title = "GetDistributionsForOrder", Text = "Une fois la commande créée, l'API Distribution (distincte de l'API Sale) liste les distributions associées à cette commande -- une par produit/support à distribuer." },
        ["dd_media"] = new() { Cat = ArchCategory.Pipeline, Title = "Distribution — Media", Text = "Pour une distribution de type Media, un simple accusé de traitement suffit (ProcessDistribution), sans écriture de carte." },
        ["dd_transport_get"] = new() { Cat = ArchCategory.Pipeline, Title = "Distribution — TransportProduct", Text = "Pour une distribution de type TransportProduct, les données de haut niveau du contrat sont d'abord récupérées (GetDistribution → DistributionInfo), avant l'écriture proprement dite sur la carte." },
        ["dd_write"] = new() { Cat = ArchCategory.Hub, Title = "Écriture de la carte", Text = "Distribue le contrat sur la carte (Distribute), l'écrit physiquement (Write card), puis calcule le résultat de distribution -- qui contient le buffer brut du contrat au format Calypso." },
        ["dd_ack"] = new() { Cat = ArchCategory.Pipeline, Title = "Accusé de distribution", Text = "Confirme la distribution auprès de l'API Distribution (AcknowledgeDistributions), en lui transmettant le résultat -- y compris, pour un TransportProduct, le buffer Calypso." },
        ["cw_trigger"] = new() { Cat = ArchCategory.Integration, Title = "Déclencheur périodique", Text = "Lance l'export à intervalle régulier -- la planification exacte n'est pas détaillée plus avant ici." },
        ["cw_source"] = new() { Cat = ArchCategory.Source, Title = "Data analytics database", Text = "Base de données analytics de Kuba, sur un compte AWS séparé de celui de l'intégration Cityway -- lue par la Lambda d'export (Get Data from Kubapay). Pas formellement confirmé qu'il s'agit du même Redshift que le détail Analytic, mais conceptuellement proche (« tables de reporting »)." },
        ["cw_export"] = new() { Cat = ArchCategory.Pipeline, Title = "AWS Export Lambda", Text = "Déclenchée périodiquement, lit les données depuis la base analytics de Kuba et dépose un fichier .zip (tables de reporting en JSON) dans le bucket S3 principal." },
        ["cw_mains3"] = new() { Cat = ArchCategory.Integration, Title = "AWS S3 (principal)", Text = "Dépôt du fichier .zip exporté, mis à disposition de Cityway." },
        ["cw_auth"] = new() { Cat = ArchCategory.Integration, Title = "Authentification (KubaPay_API)", Text = "Cityway s'authentifie avant de synchroniser les fichiers (Auth request/response) -- confirmé par un diagramme de séquence dédié à ce flux, mais absent du schéma d'architecture AWS, qui détaille les composants d'infrastructure plutôt que ce handshake applicatif." },
        ["cw_sync"] = new() { Cat = ArchCategory.Partner, Title = "Cityway (Kubapay Reporting client)", Text = "Vient chercher les données analytiques à la fréquence de son choix : récupère le fichier directement depuis le bucket S3 principal, puis en accuse réception via l'API Gateway." },
        ["cw_gateway"] = new() { Cat = ArchCategory.Integration, Title = "Amazon API Gateway", Text = "Point d'entrée exposé à Cityway pour l'accusé de réception d'un fichier (Acquit file), qui invoque la Lambda d'acquit." },
        ["cw_ack"] = new() { Cat = ArchCategory.Pipeline, Title = "AWS Acquit Lambda", Text = "Invoquée via l'API Gateway lors de l'accusé de réception d'un fichier par Cityway -- déplace ce fichier du bucket S3 principal vers le S3 tampon (Temp repository)." },
        ["cw_temps3"] = new() { Cat = ArchCategory.Integration, Title = "AWS S3 Temp repository", Text = "Le fichier y reste pendant une durée encore à définir, avant son archivage." },
        ["cw_glacier"] = new() { Cat = ArchCategory.Report, Title = "Amazon S3 Glacier", Text = "Archivage final du fichier, une fois sa période de rétention dans le S3 tampon écoulée." }
    };

    // Builds an "element" journey: one UD type, from the terminal onward.
    // Analytic comes right after the archive, as the majority path in
    // KubaPay 1.2 -- the SIL/Bulk/LGT pipeline that follows is real (its
    // own real fan-out for this element, in the SIL view, rather than the
    // general view's single "pipeline_sil" block) but is the minority,
    // legacy remainder, not the default destination. silrNode is the
    // T_SILR1 table (e.g. "sil_inspection"); each branch is one of its
    // SILR2 targets, walked to LGT before jumping back to silrNode to
    // start the next one (a linear Next/Previous walk can't show a
    // fan-out any other way). The jump-back steps have no edge to
    // highlight, same as any other cross-view step; every other hop here
    // does.
    private static ArchJourney
    ElementJourney(
        string title,
        string terminalVia,
        string silrNode,
        params (string Sil2, string Sila, string Lgt, string Via)[] branches)
    {
        var steps = new List<ArchJourneyStep>
        {
            new() { View = "general", NodeId = "terminaux" },
            new() { View = "general", NodeId = "udmanager", Via = terminalVia },
            new() { View = "udm", NodeId = "udm_apigw", Via = "(entrée dans le détail AWS de UD Manager)" },
            new() { View = "udm", NodeId = "udm_lambda" },
            new() { View = "udm", NodeId = "udm_s3in" },
            new() { View = "udm", NodeId = "udm_sqs" },
            new() { View = "udm", NodeId = "udm_ecs", Via = "déclenche" },
            new() { View = "udm", NodeId = "udm_archive", Via = "OK" },
            new() { View = "general", NodeId = "analytic", Via = "(retour vue générale) Extraction Analytic — chemin majoritaire en KP1.2" },
            new() { View = "general", NodeId = "pipeline_bulk", Via = "(en parallèle depuis l'archive, chemin minoritaire / legacy en KP1.2) Extraction UD" },
            new() { View = "sil", NodeId = "sil_bulk", Via = "(entrée dans le détail SIL)" },
            new() { View = "sil", NodeId = silrNode, Via = "Insertion T_SILR1" }
        };

        for (var i = 0; i < branches.Length; i++)
        {
            var (sil2, sila, lgt, via) = branches[i];

            if (i > 0)
            {
                steps.Add(new() { View = "sil", NodeId = silrNode, Via = via });
            }

            steps.Add(new() { View = "sil", NodeId = sil2, Via = i == 0 ? via : null });
            steps.Add(new() { View = "sil", NodeId = sila });
            steps.Add(new() { View = "sil", NodeId = lgt });
        }

        steps.Add(new() { View = "general", NodeId = "kubapay", Via = "(chemin legacy) Session complète → visible dans KubaPay" });

        return new ArchJourney { Title = title, Steps = steps };
    }

    public static readonly IReadOnlyDictionary<string, ArchJourney> Journeys = new Dictionary<string, ArchJourney>
    {
        // Brique journeys give a short, component-focused tour (what feeds
        // this brique, what it hands off to) -- as opposed to a Composant
        // journey, which follows one specific data artifact end to end.
        // "eO" is one of the four terminal types (PAX, EMB, TPV, eO); since
        // there's no eO-specific detail view, this reuses the generic
        // terminal-to-KubaPay walk (the module's former "Terminaux" brique),
        // just retitled and flagged at the first hop.
        ["brique_eo"] = new()
        {
            Title = "eO : terminal → UD Manager → Analytic (puis Bulk → SIL → LGT → KubaPay, legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "terminaux" },
                new() { View = "general", NodeId = "udmanager", Via = "eO : ventes / validations / contrôles" },
                new() { View = "udm", NodeId = "udm_apigw", Via = "(entrée dans le détail AWS de UD Manager)" },
                new() { View = "udm", NodeId = "udm_lambda" },
                new() { View = "udm", NodeId = "udm_s3in" },
                new() { View = "udm", NodeId = "udm_sqs" },
                new() { View = "udm", NodeId = "udm_ecs", Via = "déclenche" },
                new() { View = "udm", NodeId = "udm_archive", Via = "OK" },
                new() { View = "general", NodeId = "analytic", Via = "(retour vue générale) Extraction Analytic — chemin majoritaire en KP1.2" },
                new() { View = "general", NodeId = "pipeline_bulk", Via = "(en parallèle depuis l'archive, chemin minoritaire / legacy en KP1.2) Extraction UD" },
                new() { View = "general", NodeId = "pipeline_sil" },
                new() { View = "general", NodeId = "pipeline_lgt" },
                new() { View = "general", NodeId = "kubapay", Via = "(chemin legacy) Session complète → visible dans KubaPay" }
            }
        },

        // A tap on an EMV equipment (eO) is a case apart from the other UD
        // types: it goes to LittlePay first, not to UD Manager, and comes
        // back through the KSI (Kuba SMO Interface) before eO prices it
        // and reports the valued tap back to LittlePay. In parallel, like
        // Nexum, eO still sends its own UD (validation) into UD Manager so
        // the ride surfaces in Analytic too -- see BuildEo() for the full
        // bidirectional detail.
        ["tapemv"] = new()
        {
            Title = "Tap EMV : eO → LittlePay → KSI → eO (tarification) → UD Manager (puis Analytic)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "terminaux" },
                new() { View = "eo", NodeId = "eo_embarque", Via = "(entrée dans le détail EMV -- équipement eO)" },
                new() { View = "eo", NodeId = "eo_littlepay", Via = "tap EMV (carte bancaire sans contact)" },
                new() { View = "eo", NodeId = "eo_ksi_in", Via = "webhook transaction_received (HMAC)" },
                new() { View = "eo", NodeId = "eo_sqs_in" },
                new() { View = "eo", NodeId = "eo_core", Via = "QueueService" },
                new() { View = "eo", NodeId = "eo_sqs_out", Via = "QueueServiceOut" },
                new() { View = "eo", NodeId = "eo_ksi_out" },
                new() { View = "eo", NodeId = "eo_littlepay", Via = "tap valorisé (tarif calculé), renvoyé à LittlePay" },
                new() { View = "eo", NodeId = "eo_udm", Via = "(en parallèle depuis eO) UD validation vers UD Manager" },
                new() { View = "general", NodeId = "udmanager", Via = "(retour vue générale) devient une UD consolidée" },
                new() { View = "general", NodeId = "analytic", Via = "Extraction Analytic — chemin majoritaire en KP1.2" },
                new() { View = "general", NodeId = "pipeline_bulk", Via = "(en parallèle depuis l'archive, chemin minoritaire / legacy en KP1.2) Extraction UD" },
                new() { View = "general", NodeId = "pipeline_sil" },
                new() { View = "general", NodeId = "pipeline_lgt" },
                new() { View = "general", NodeId = "kubapay", Via = "(chemin legacy) Session complète → visible dans KubaPay" }
            }
        },

        // Nexum's own brique tour: both sync directions, briefly -- not
        // followed all the way to KubaPay (that's what Tap EMV is for).
        ["nexum"] = new()
        {
            Title = "Nexum : webhook (validations) et synchronisation (topologie, tarifs, zones, débrayage)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "nexum" },
                new() { View = "general", NodeId = "nexumint", Via = "Webhook (validations)" },
                new() { View = "nexum", NodeId = "ni_src", Via = "(entrée dans le détail AWS -- sens Nexum → Kuba)" },
                new() { View = "nexum", NodeId = "ni_push_kubacache", Via = "(sens Kuba → Nexum) à chaque nouvelle version / envoi de paramétrage" },
                new() { View = "nexum", NodeId = "ni_push_generator", Via = "export GTFS puis synchronisation" },
                new() { View = "nexum", NodeId = "ni_push_nexum", Via = "topologie / zones / tarifs / débrayage" }
            }
        },

        ["brique_prepare"] = new()
        {
            Title = "Prepare : WS Vente → Prepare+ → UD Manager (legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "wsvente" },
                new() { View = "wsvente", NodeId = "wv_wsvente", Via = "(entrée dans le détail WS Vente / SDD)" },
                new() { View = "wsvente", NodeId = "wv_prepare", Via = "XML (vente ≤2303)" },
                new() { View = "wsvente", NodeId = "wv_udmanager", Via = "UD vente (legacy)" }
            }
        },

        ["brique_sdd"] = new()
        {
            Title = "SDD : TPV → SDD → Prepare+ (legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "wsvente" },
                new() { View = "wsvente", NodeId = "wv_tpv", Via = "(entrée dans le détail WS Vente / SDD)" },
                new() { View = "wsvente", NodeId = "wv_sdd", Via = "accusés, image carte, alarmes / gamme tarifaire, paramétrage" },
                new() { View = "wsvente", NodeId = "wv_prepare", Via = "XML" }
            }
        },

        ["brique_bulk"] = new()
        {
            Title = "Bulk : extraction UD → SIL",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "pipeline_bulk" },
                new() { View = "sil", NodeId = "sil_bulk", Via = "(entrée dans le détail SIL) téléchargement depuis datalake/ExtractionXML" },
                new() { View = "general", NodeId = "pipeline_sil", Via = "(retour vue générale) reconstruction de la session" }
            }
        },

        ["brique_sil"] = new()
        {
            Title = "SIL : reconstruction de session → Logitran",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "pipeline_bulk" },
                new() { View = "general", NodeId = "pipeline_sil", Via = "reconstruction de la session" },
                new() { View = "general", NodeId = "pipeline_lgt", Via = "tables finales" }
            }
        },

        ["brique_kp"] = new()
        {
            Title = "KP : WebHook → CCH / Titan / Compensation",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "kubapay" },
                new() { View = "kubapay", NodeId = "kp_webhook", Via = "(entrée dans le détail KubaPay)" },
                new() { View = "kubapay", NodeId = "kp_cch", Via = "CchIntegration (Lambda)" },
                new() { View = "kubapay", NodeId = "kp_webhook", Via = "(retour à WebHook) branche Titan" },
                new() { View = "kubapay", NodeId = "kp_titan", Via = "Titan vente" },
                new() { View = "kubapay", NodeId = "kp_webhook", Via = "(retour à WebHook) branche Compensation" },
                new() { View = "kubapay", NodeId = "kp_compensation" }
            }
        },

        ["fichiersdd"] = new()
        {
            Title = "Fichier SDD : TPV → SDD → Prepare+ (legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "wsvente" },
                new() { View = "wsvente", NodeId = "wv_tpv", Via = "(entrée dans le détail WS Vente / SDD)" },
                new() { View = "wsvente", NodeId = "wv_sdd", Via = "SyncBackPro / SFTP" },
                new() { View = "wsvente", NodeId = "wv_prepare", Via = "XML (image carte, alarmes)" }
            }
        },

        ["fichierbulk"] = new()
        {
            Title = "Fichier Bulk : Bulk → SIL → Logitran → KubaPay (legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "pipeline_bulk" },
                new() { View = "sil", NodeId = "sil_bulk", Via = "(entrée dans le détail SIL) téléchargement depuis datalake/ExtractionXML" },
                new() { View = "general", NodeId = "pipeline_sil", Via = "(retour vue générale) reconstruction de la session" },
                new() { View = "general", NodeId = "pipeline_lgt", Via = "tables finales" },
                new() { View = "general", NodeId = "kubapay", Via = "(chemin legacy) session complète → visible dans KubaPay" }
            }
        },

        ["statprepare"] = new()
        {
            Title = "Stat Prepare : Prepare+ → Bulk → SIL → Logitran → KubaPay (legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "wsvente" },
                new() { View = "wsvente", NodeId = "wv_prepare", Via = "(entrée dans le détail WS Vente / SDD)" },
                new() { View = "general", NodeId = "pipeline_bulk", Via = "(retour vue générale) extraction" },
                new() { View = "sil", NodeId = "sil_bulk", Via = "(entrée dans le détail SIL) téléchargement depuis datalake/ExtractionXML" },
                new() { View = "general", NodeId = "pipeline_sil", Via = "(retour vue générale) reconstruction de la session" },
                new() { View = "general", NodeId = "pipeline_lgt", Via = "tables finales" },
                new() { View = "general", NodeId = "kubapay", Via = "(chemin legacy) session complète → visible dans KubaPay" }
            }
        },

        ["pvfraud"] = new()
        {
            Title = "PV Fraud : PDC → Concentrateur → FLOW → S3 → Lambda → Titan",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "kubapay" },
                new() { View = "kubapay", NodeId = "kp_titan_pdc", Via = "(entrée dans le détail KubaPay)" },
                new() { View = "kubapay", NodeId = "kp_titan_concentrateur", Via = "SFTP" },
                new() { View = "kubapay", NodeId = "kp_titan_flow", Via = "relais fichier" },
                new() { View = "kubapay", NodeId = "kp_titan_s3", Via = "dépôt S3" },
                new() { View = "kubapay", NodeId = "kp_titan_lambda", Via = "déclenche" },
                new() { View = "kubapay", NodeId = "kp_titan", Via = "StartImportExport" }
            }
        },

        ["statscch"] = new()
        {
            Title = "Stats CCH : WebHook → CCH → Glue → Redshift → QuickSight",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "kubapay" },
                new() { View = "kubapay", NodeId = "kp_webhook", Via = "(entrée dans le détail KubaPay)" },
                new() { View = "kubapay", NodeId = "kp_cch", Via = "CchIntegration (Lambda)" },
                new() { View = "cch", NodeId = "cch_aurora", Via = "(entrée dans le détail CCH)" },
                new() { View = "cch", NodeId = "cch_glue", Via = "répartition" },
                new() { View = "cch", NodeId = "cch_redshift" },
                new() { View = "cch", NodeId = "cch_quicksight" }
            }
        },

        ["statfinance"] = new()
        {
            Title = "Stat Finance : S3 financialdomain → WebHook",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "kubapay" },
                new() { View = "kubapay", NodeId = "kp_financial", Via = "(entrée dans le détail KubaPay)" },
                new() { View = "kubapay", NodeId = "kp_webhook", Via = "order.received / validation.received" }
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
        },

        // By element rather than by brick: follows one specific UD type
        // through its real, full fan-out in the SIL view instead of
        // stopping at the general "pipeline_sil" block. See ElementJourney
        // for how a fan-out is walked with a linear Next/Previous.
        ["service"] = ElementJourney(
            "Service : PDC → UD Manager → Analytic (puis SIL → LGT, legacy)",
            "Fin de service",
            "sil_service",
            ("sil2_session", "sila_session", "lgt_session", "Table tampon de session")),

        ["stop"] = ElementJourney(
            "Stop : PDC → UD Manager → Analytic (puis SIL Session / Arrêt / Mission → LGT, legacy)",
            "Passages aux arrêts",
            "sil_stop",
            ("sil2_session", "sila_session", "lgt_session", "branche Session"),
            ("sil2_arret", "sila_arret", "lgt_arret", "(retour à Stop) branche Arrêt"),
            ("sil2_mission", "sila_mission", "lgt_mission", "(retour à Stop) branche Mission")),

        // Validation's own Transaction branch forks a second time at the
        // SILR2 -> SILA step (one source, two targets: Transaction and
        // Transaction_Delo) -- the one case in the whole SIL mapping where
        // a single element needs a nested jump-back, so it's hand-written
        // rather than built from ElementJourney.
        ["validation"] = new()
        {
            Title = "Validation : PDC → UD Manager → Analytic (puis SIL Transaction / Session / Mission / Arrêt → LGT, legacy)",
            Steps = new List<ArchJourneyStep>
            {
                new() { View = "general", NodeId = "terminaux" },
                new() { View = "general", NodeId = "udmanager", Via = "Validations" },
                new() { View = "udm", NodeId = "udm_apigw", Via = "(entrée dans le détail AWS de UD Manager)" },
                new() { View = "udm", NodeId = "udm_lambda" },
                new() { View = "udm", NodeId = "udm_s3in" },
                new() { View = "udm", NodeId = "udm_sqs" },
                new() { View = "udm", NodeId = "udm_ecs", Via = "déclenche" },
                new() { View = "udm", NodeId = "udm_archive", Via = "OK" },
                new() { View = "general", NodeId = "analytic", Via = "(retour vue générale) Extraction Analytic — chemin majoritaire en KP1.2" },
                new() { View = "general", NodeId = "pipeline_bulk", Via = "(en parallèle depuis l'archive, chemin minoritaire / legacy en KP1.2) Extraction UD" },
                new() { View = "sil", NodeId = "sil_bulk", Via = "(entrée dans le détail SIL)" },
                new() { View = "sil", NodeId = "sil_validation", Via = "Insertion T_SILR1" },
                new() { View = "sil", NodeId = "sil2_transaction", Via = "branche Transaction" },
                new() { View = "sil", NodeId = "sila_transaction" },
                new() { View = "sil", NodeId = "lgt_transaction" },
                new() { View = "sil", NodeId = "sil2_transaction", Via = "(retour à Transaction) seconde cible SILA" },
                new() { View = "sil", NodeId = "sila_transaction_delo" },
                new() { View = "sil", NodeId = "lgt_transaction_delo" },
                new() { View = "sil", NodeId = "sil_validation", Via = "(retour à Validation) branche Session" },
                new() { View = "sil", NodeId = "sil2_session" },
                new() { View = "sil", NodeId = "sila_session" },
                new() { View = "sil", NodeId = "lgt_session" },
                new() { View = "sil", NodeId = "sil_validation", Via = "(retour à Validation) branche Mission" },
                new() { View = "sil", NodeId = "sil2_mission" },
                new() { View = "sil", NodeId = "sila_mission" },
                new() { View = "sil", NodeId = "lgt_mission" },
                new() { View = "sil", NodeId = "sil_validation", Via = "(retour à Validation) branche Arrêt" },
                new() { View = "sil", NodeId = "sil2_arret" },
                new() { View = "sil", NodeId = "sila_arret" },
                new() { View = "sil", NodeId = "lgt_arret" },
                new() { View = "general", NodeId = "kubapay", Via = "(chemin legacy) Session complète → visible dans KubaPay" }
            }
        },

        ["inspection"] = ElementJourney(
            "Inspection : PDC → UD Manager → Analytic (puis SIL Session / Contrôle / Localisation → LGT, legacy)",
            "Contrôles (PDC)",
            "sil_inspection",
            ("sil2_session", "sila_session", "lgt_session", "branche Session"),
            ("sil2_controle", "sila_controle", "lgt_controle", "(retour à Inspection) branche Contrôle"),
            ("sil2_localisation", "sila_localisation", "lgt_localisation", "(retour à Inspection) branche Localisation")),

        ["order"] = ElementJourney(
            "Order / vente : PDC → UD Manager → Analytic (puis SIL Facture / Localisation VAS / Session → LGT, legacy)",
            "Commandes (ventes)",
            "sil_order",
            ("sil2_facture", "sila_facture", "lgt_facture", "branche Facture"),
            ("sil2_localisation_vas", "sila_localisation_vas", "lgt_localisation_vas", "(retour à Order) branche Localisation VAS"),
            ("sil2_session", "sila_session", "lgt_session", "(retour à Order) branche Session"))
    };

    private static List<(double X, double Y)> Pts(params (double X, double Y)[] points) => points.ToList();
}
