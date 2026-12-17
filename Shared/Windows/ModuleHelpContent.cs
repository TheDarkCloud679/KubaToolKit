namespace KubaToolKit.Shared.Windows;

// What a module's "?" help popup (ModuleHelpWindow) shows -- a short
// summary of what the module is for, then a handful of sections (e.g.
// "Log groups tree", "Downloads") each listing the terms/controls a
// newcomer wouldn't immediately recognize.
public class ModuleHelpContent
{
    public string ModuleName { get; set; } = "";

    public string Summary { get; set; } = "";

    public List<ModuleHelpSection> Sections { get; set; } = new();
}

public class ModuleHelpSection
{
    public string Heading { get; set; } = "";

    public List<ModuleHelpTerm> Terms { get; set; } = new();
}

public class ModuleHelpTerm
{
    public string Term { get; set; } = "";

    public string Description { get; set; } = "";
}
