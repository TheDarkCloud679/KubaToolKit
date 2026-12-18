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
    private static readonly Color ErrorColor = Color.FromRgb(0xE5, 0x48, 0x4D);
    private static readonly Color SaleColor = Color.FromRgb(0x1E, 0x9E, 0x6B);
    private static readonly Color ValidationColor = Color.FromRgb(0x0C, 0x85, 0x99);
    private static readonly Color ControlColor = Color.FromRgb(0xC9, 0x87, 0x1B);
    private static readonly Color MaintenanceColor = Color.FromRgb(0x7C, 0x5C, 0xBF);
    private static readonly Color CardColor = Color.FromRgb(0xE0, 0x5A, 0x3C);
    private static readonly Color EquipmentColor = Color.FromRgb(0x2F, 0x6F, 0xED);
    private static readonly Color NeutralColor = Color.FromRgb(0x68, 0x70, 0x7E);

    private static readonly (string Keyword, Color Color)[] KeywordColors =
    [
        ("erreur", ErrorColor),
        ("vente", SaleColor),
        ("facture", SaleColor),
        ("paiement", SaleColor),
        ("validation", ValidationColor),
        ("course", ValidationColor),
        ("arrêt", ValidationColor),
        ("comptage", ValidationColor),
        ("contrôle", ControlColor),
        ("infraction", ControlColor),
        ("verbal", ControlColor),
        ("évènement", ControlColor),
        ("maintenance", MaintenanceColor),
        ("carte", CardColor),
        ("télévente", CardColor),
        ("télémodification", CardColor),
        ("organe", EquipmentColor),
        ("monétique", EquipmentColor),
        ("stock", EquipmentColor),
        ("sam", EquipmentColor),
        ("flux", EquipmentColor),
        ("reverse", EquipmentColor),
        ("contenu", EquipmentColor)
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
