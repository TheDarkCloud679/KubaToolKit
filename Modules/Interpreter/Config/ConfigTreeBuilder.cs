using System.Collections.ObjectModel;
using System.IO;
using KubaToolKit.Shared.Services;

namespace KubaToolKit.Modules.Interpreter.Config;

public static class ConfigTreeBuilder
{
    public static ObservableCollection<ConfigTreeNode>
    Build(
        string rootPath)
    {
        var result = new ObservableCollection<ConfigTreeNode>();

        if (!Directory.Exists(rootPath))
        {
            return result;
        }

        foreach (var node in BuildChildren(rootPath))
        {
            result.Add(node);
        }

        return result;
    }

    private static List<ConfigTreeNode>
    BuildChildren(
        string directoryPath)
    {
        var nodes = new List<ConfigTreeNode>();

        IEnumerable<string> directories;
        IEnumerable<string> files;

        try
        {
            directories = Directory.GetDirectories(directoryPath);
            files = Directory.GetFiles(directoryPath);
        }
        catch (Exception ex)
        {
            Logger.Error($"ConfigTreeBuilder: failed to list '{directoryPath}'.", ex);

            return nodes;
        }

        foreach (var directory in directories.OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
        {
            var node =
                new ConfigTreeNode
                {
                    Name = Path.GetFileName(directory),
                    FullPath = directory,
                    IsDirectory = true
                };

            foreach (var child in BuildChildren(directory))
            {
                node.Children.Add(child);
            }

            nodes.Add(node);
        }

        foreach (var file in files.OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
        {
            nodes.Add(
                new ConfigTreeNode
                {
                    Name = Path.GetFileName(file),
                    FullPath = file,
                    IsDirectory = false
                });
        }

        return nodes;
    }
}
