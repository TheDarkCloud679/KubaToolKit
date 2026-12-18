using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace KubaToolKit.Modules.Interpreter.Stats;

// VisuStat's own record types aren't named consistently enough to map
// one by one (every ud/*.xml spells "description" a little differently,
// and the user's own config could add more), so these are grouped by
// keyword into the same domains stats.xml itself groups its <import>s
// under (VENTE/VALIDATION/CONTROLE/MAINTENANCE/CARTE/equipment), each
// domain getting its own color -- checked in order, most specific
// (actual decode failures) first.
internal static class StatRecordTypeColors
{
    private static readonly Color RedColor = Color.FromRgb(0xE5, 0x48, 0x4D);
    private static readonly Color TurquoiseColor = Color.FromRgb(0x0C, 0x85, 0x99);
    private static readonly Color GreenColor = Color.FromRgb(0x1E, 0x9E, 0x6B);
    private static readonly Color AmberColor = Color.FromRgb(0xC9, 0x87, 0x1B);
    private static readonly Color VioletColor = Color.FromRgb(0x7C, 0x5C, 0xBF);
    private static readonly Color OrangeColor = Color.FromRgb(0xE0, 0x5A, 0x3C);
    private static readonly Color YellowColor = Color.FromRgb(0xD9, 0xB2, 0x1A);
    private static readonly Color BlueColor = Color.FromRgb(0x2F, 0x6F, 0xED);
    private static readonly Color LightGrayColor = Color.FromRgb(0xB8, 0xBD, 0xC7);
    private static readonly Color NeutralColor = Color.FromRgb(0x68, 0x70, 0x7E);

    // Checked in order -- most specific first, so e.g. "image carte"
    // (yellow) is caught before the generic "carte" (orange), and
    // "postpaiement" (green, same domain as validation) before the
    // generic "paiement" (turquoise, the sale/invoice domain).
    private static readonly (string Keyword, Color Color)[] KeywordColors =
    [
        ("erreur", RedColor),
        ("alarme", RedColor),
        ("image carte", YellowColor),
        ("attribut", BlueColor),
        ("maintenance", VioletColor),
        ("session", LightGrayColor),
        ("validation", GreenColor),
        ("course", GreenColor),
        ("arrêt", GreenColor),
        ("comptage", GreenColor),
        ("postpaiement", GreenColor),
        ("contrôle", AmberColor),
        ("infraction", AmberColor),
        ("verbal", AmberColor),
        ("évènement", AmberColor),
        ("carte", OrangeColor),
        ("télévente", OrangeColor),
        ("télémodification", OrangeColor),
        ("vente", TurquoiseColor),
        ("facture", TurquoiseColor),
        ("paiement", TurquoiseColor),
        ("organe", BlueColor),
        ("monétique", BlueColor),
        ("stock", BlueColor),
        ("sam", BlueColor),
        ("flux", BlueColor),
        ("reverse", BlueColor),
        ("contenu", BlueColor)
    ];

    public static Color
    Get(
        string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return NeutralColor;
        }

        var lowered = description.ToLowerInvariant();

        foreach (var (keyword, color) in KeywordColors)
        {
            if (lowered.Contains(keyword))
            {
                return color;
            }
        }

        return NeutralColor;
    }
}

public sealed class StatRecordTypeBadgeBackgroundConverter
    : IValueConverter
{
    public object
    Convert(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture)
    {
        var color = StatRecordTypeColors.Get(value as string);

        var brush = new SolidColorBrush(Color.FromArgb(36, color.R, color.G, color.B));
        brush.Freeze();

        return brush;
    }

    public object
    ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class StatRecordTypeBadgeForegroundConverter
    : IValueConverter
{
    public object
    Convert(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture)
    {
        var brush = new SolidColorBrush(StatRecordTypeColors.Get(value as string));
        brush.Freeze();

        return brush;
    }

    public object
    ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture) =>
        throw new NotSupportedException();
}
