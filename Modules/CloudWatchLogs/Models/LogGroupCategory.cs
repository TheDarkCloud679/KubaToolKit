namespace KubaToolKit.Modules.CloudWatchLogs.Models;

public class LogGroupCategory
{
    public string
        Name
    {
        get;
        set;
    } = "";

    public List<string>
        Patterns
    {
        get;
        set;
    } =
        new();

    // Lets a top-level category (e.g. "Lambda") be split further by its
    // own patterns (e.g. "Contract", "Customer") -- a log group that
    // doesn't match any of these just stays directly under the parent
    // category, same as before this existed.
    public List<LogGroupCategory>
        SubCategories
    {
        get;
        set;
    } =
        new();
}