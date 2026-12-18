using System.Collections.ObjectModel;

namespace KubaToolKit.Modules.Interpreter.Config;

// One entry in the opened folder's own tree (a profile, a merge/copy
// category, or a file inside it) -- mirrors the real folder structure
// as-is rather than assuming a fixed layout, so it still works if a
// project's own folders don't match the usual profile/merge/copy shape.
public class ConfigTreeNode
{
    public required string Name { get; init; }

    public required string FullPath { get; init; }

    public required bool IsDirectory { get; init; }

    public ObservableCollection<ConfigTreeNode> Children { get; } = new();
}
