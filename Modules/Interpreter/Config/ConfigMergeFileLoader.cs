using System.Xml.Linq;

namespace KubaToolKit.Modules.Interpreter.Config;

// Recognizes PAX's own "merge" config format: a <config> root whose
// every child is a <param name="..." value="..." level="N"/> -- every
// merge/*.xml file across every profile follows this exact shape, so
// detecting it by content (rather than by folder name) also covers a
// param file the user's own project happens to keep somewhere else.
public static class ConfigMergeFileLoader
{
    public static bool
    TryLoad(
        string filePath,
        out List<ConfigParam> parameters)
    {
        parameters = [];

        XElement? root;

        try
        {
            root = XDocument.Load(filePath).Root;
        }
        catch
        {
            return false;
        }

        if (root == null || root.Name.LocalName != "config")
        {
            return false;
        }

        var children = root.Elements().ToList();

        if (children.Count > 0 && children.Any(e => e.Name.LocalName != "param"))
        {
            return false;
        }

        foreach (var param in children)
        {
            var name = (string?)param.Attribute("name");
            var value = (string?)param.Attribute("value");

            if (name == null || value == null)
            {
                return false;
            }

            parameters.Add(
                new ConfigParam
                {
                    Name = name,
                    Value = value,
                    Level = (int?)param.Attribute("level")
                });
        }

        return true;
    }
}
