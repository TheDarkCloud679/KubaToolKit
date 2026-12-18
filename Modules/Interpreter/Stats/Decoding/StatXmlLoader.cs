using System.IO;
using System.Xml.Linq;

namespace KubaToolKit.Modules.Interpreter.Stats.Decoding;

// Resolves VisuStat's own config files -- a root file (named stat2.xml
// in a real VisuStat install) that <import>s config/types.xml,
// config/lists.xml (itself importing per-device list files) and
// config/stats.xml (itself importing one ud/*.xml per record type) --
// into one in-memory tree, then extracts the 3 things the interpreter
// needs: the type catalog, the value-label lists, and the record switch.
public static class StatXmlLoader
{
    public static StatDefinitions
    Load(
        string rootFilePath)
    {
        var root = LoadAndResolveImports(rootFilePath);

        FlattenWrappers(root);

        var typesElement =
            root.Descendants("types").FirstOrDefault()
            ?? throw new InvalidOperationException("No <types> section found (expected one, directly or via <import>).");

        var listsElement = root.Descendants("lists").FirstOrDefault();

        var switchElement =
            root.Descendants("switch").FirstOrDefault(e => (string?)e.Attribute("name") == "entete")
            ?? throw new InvalidOperationException("No top-level <switch name=\"entete\"> found (expected under <statistique>).");

        var types = LoadTypes(typesElement);
        var (globalLists, configLists) = listsElement != null ? LoadLists(listsElement) : (new(), new());

        return
            new StatDefinitions
            {
                RecordSwitch = switchElement,
                Types = types,
                GlobalLists = globalLists,
                ConfigLists = configLists
            };
    }

    // Loads one XML file and replaces every <import file="..."/> it
    // contains (at any depth) with the imported file's own content,
    // already fully resolved itself. Every import is kept as a single
    // element -- a <types>/<lists>/<options>/<statistique>/<case>/
    // <list_def> all carry meaning (or scoping) of their own -- except
    // <cases>, a bare wrapper some ud/*.xml files use to hold several
    // <case> definitions at once: that one is spliced away so its
    // <case> children land as direct children of the enclosing
    // <switch>, exactly where a single <case> import would have.
    private static XElement
    LoadAndResolveImports(
        string filePath)
    {
        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? "";
        var root = XDocument.Load(filePath).Root
            ?? throw new InvalidOperationException($"'{filePath}' has no root element.");

        ResolveImports(root, baseDirectory);

        return root;
    }

    private static void
    ResolveImports(
        XElement container,
        string baseDirectory)
    {
        foreach (var child in container.Elements().ToList())
        {
            if (child.Name.LocalName == "import")
            {
                var relativePath =
                    (string?)child.Attribute("file")
                    ?? throw new InvalidOperationException("<import> with no file attribute.");

                var importedRoot = LoadAndResolveImports(Path.Combine(baseDirectory, relativePath));

                object[] replacement =
                    importedRoot.Name.LocalName == "cases"
                        ? importedRoot.Elements().Cast<object>().ToArray()
                        : [importedRoot];

                child.ReplaceWith(replacement);
            }
            else
            {
                ResolveImports(child, baseDirectory);
            }
        }
    }

    // <stat_def config="..." project="...">...</stat_def> groups a batch
    // of record-type imports in stats.xml purely for readability (by
    // equipment/project) -- it carries no decoding meaning (header
    // bytes are unique across the whole format, config or not), so it's
    // flattened away here, leaving its imported <case>s as direct
    // children of the enclosing <switch>, exactly like an unwrapped one.
    private static void
    FlattenWrappers(
        XElement container)
    {
        foreach (var child in container.Elements().ToList())
        {
            if (child.Name.LocalName == "stat_def" || child.Name.LocalName == "cases")
            {
                child.ReplaceWith(child.Elements().Cast<object>().ToArray());
            }
        }

        foreach (var child in container.Elements())
        {
            FlattenWrappers(child);
        }
    }

    private static Dictionary<string, StatType>
    LoadTypes(
        XElement typesElement)
    {
        var result = new Dictionary<string, StatType>();

        foreach (var typeElement in typesElement.Elements("type"))
        {
            var name = (string?)typeElement.Attribute("name");

            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var kindText = (string?)typeElement.Attribute("type") ?? "num";

            var kind =
                kindText switch
                {
                    "str" => StatTypeKind.Str,
                    "date" => StatTypeKind.Date,
                    "buffer" => StatTypeKind.Buffer,
                    _ => StatTypeKind.Num
                };

            result[name] =
                new StatType
                {
                    Name = name,
                    Kind = kind,
                    LengthBytes = (int?)typeElement.Attribute("len") ?? 1,
                    BigEndian = (string?)typeElement.Attribute("encoding") == "motorola",
                    Format = (string?)typeElement.Attribute("format") ?? ""
                };
        }

        return result;
    }

    private static (Dictionary<string, Dictionary<string, string>> Global, Dictionary<string, Dictionary<string, string>> Scoped)
    LoadLists(
        XElement listsElement)
    {
        var global = new Dictionary<string, Dictionary<string, string>>();
        var scoped = new Dictionary<string, Dictionary<string, string>>();

        foreach (var element in listsElement.Elements())
        {
            if (element.Name.LocalName == "list")
            {
                var (name, items) = LoadListItems(element);

                if (name != null)
                {
                    global[name] = items;
                }
            }
            else if (element.Name.LocalName == "list_def")
            {
                var configs = ((string?)element.Attribute("config") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                foreach (var listElement in element.Elements("list"))
                {
                    var (name, items) = LoadListItems(listElement);

                    if (name == null)
                    {
                        continue;
                    }

                    foreach (var config in configs)
                    {
                        scoped[$"{config}|{name}"] = items;
                    }
                }
            }
        }

        return (global, scoped);
    }

    private static (string? Name, Dictionary<string, string> Items)
    LoadListItems(
        XElement listElement)
    {
        var name = (string?)listElement.Attribute("name");
        var items = new Dictionary<string, string>();

        foreach (var item in listElement.Elements("item"))
        {
            var value = (string?)item.Attribute("value");
            var itemName = (string?)item.Attribute("name");

            // Normalized to a plain decimal string (some entries are
            // written with a leading zero, e.g. value="09") so a lookup
            // by the decoded numeric value always matches regardless of
            // how the list's own XML happened to format it.
            if (value != null && itemName != null && long.TryParse(value, out var numericValue))
            {
                items[numericValue.ToString()] = itemName;
            }
        }

        return (name, items);
    }
}
