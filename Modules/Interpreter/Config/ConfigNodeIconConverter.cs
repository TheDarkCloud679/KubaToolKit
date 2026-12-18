using System.Globalization;
using System.Windows.Data;

namespace KubaToolKit.Modules.Interpreter.Config;

// A folder vs. a plain document, matching the icon style already used
// elsewhere in the app (e.g. the Tables file list).
public sealed class ConfigNodeIconConverter
    : IValueConverter
{
    public static readonly ConfigNodeIconConverter Instance = new();

    private const string FolderPath = "M3,6 L10,6 L12,8 L21,8 L21,18 L3,18 Z";
    private const string FilePath = "M6,3 L14,3 L18,7 L18,21 L6,21 Z M14,3 L14,7 L18,7";

    public object
    Convert(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture) =>
        value is true ? FolderPath : FilePath;

    public object
    ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture) =>
        throw new NotSupportedException();
}
