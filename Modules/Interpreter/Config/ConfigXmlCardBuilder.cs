using System.Xml.Linq;
using KubaToolKit.Modules.Interpreter.Tables.Decoding;

namespace KubaToolKit.Modules.Interpreter.Config;

// Turns ANY xml file into the same flat, depth-tagged field list Tables
// and Stats already produce, so it renders through the exact same Cards
// system (TableCardViewBuilder) -- not just the narrow "merge" param/
// value/level shape ConfigMergeFileLoader recognizes. An element with
// its own children becomes a card (labeled by its own name/id/type/
// value attribute, whichever it has) one level deeper; a childless
// element becomes one field -- its text if it has any, its own
// name/value attribute pair if it has that shape (like a merge
// <param>), its name attribute's value if just that (other attributes
// folded in alongside), or one field per attribute otherwise, which is
// what lets a repeating list of them (e.g. a <message id=".." value=
// ".."/> per language string) tile into the same numbered-card
// grouping Tables' own repeated entries already get.
public static class ConfigXmlCardBuilder
{
    public static List<DecodedField>?
    TryBuild(
        string filePath)
    {
        XElement? root;

        try
        {
            root = XDocument.Load(filePath).Root;
        }
        catch
        {
            return null;
        }

        if (root == null)
        {
            return null;
        }

        var fields = new List<DecodedField>();

        EmitAttributes(root, fields, 0, null);
        EmitChildren(root, fields, 0);

        return fields;
    }

    private static void
    EmitChildren(
        XElement element,
        List<DecodedField> output,
        int depth)
    {
        foreach (var child in element.Elements())
        {
            var hasChildren = child.Elements().Any();
            var text = child.Nodes().OfType<XText>().Select(t => t.Value.Trim()).FirstOrDefault(t => t.Length > 0);
            var attributes = child.Attributes().ToList();

            if (hasChildren)
            {
                var (label, excludedAttribute) = GetContainerLabel(child, attributes);

                output.Add(NewField(label, "", depth));
                EmitAttributes(child, output, depth + 1, excludedAttribute);
                EmitChildren(child, output, depth + 1);

                continue;
            }

            if (!string.IsNullOrEmpty(text))
            {
                output.Add(NewField(child.Name.LocalName, text, depth));

                continue;
            }

            if (attributes.Count == 0)
            {
                continue;
            }

            var nameAttribute = attributes.FirstOrDefault(a => a.Name.LocalName == "name");
            var valueAttribute = attributes.FirstOrDefault(a => a.Name.LocalName == "value");

            if (nameAttribute != null && valueAttribute != null)
            {
                var extras = FormatExtras(attributes, "name", "value");

                output.Add(
                    NewField(
                        nameAttribute.Value,
                        extras.Length > 0 ? $"{valueAttribute.Value} ({extras})" : valueAttribute.Value,
                        depth));
            }
            else if (nameAttribute != null)
            {
                var extras = FormatExtras(attributes, "name");

                output.Add(
                    NewField(
                        child.Name.LocalName,
                        extras.Length > 0 ? $"{nameAttribute.Value} ({extras})" : nameAttribute.Value,
                        depth));
            }
            else if (attributes.Count == 1)
            {
                // No "name" to go by, but still just the one attribute
                // (e.g. <language value="fr"/>, <stop id="4123"/>) -- the
                // element's own tag says more than the attribute's own
                // name would ("language = fr", not "value = fr").
                output.Add(NewField(child.Name.LocalName, attributes[0].Value, depth));
            }
            else
            {
                foreach (var attribute in attributes)
                {
                    output.Add(NewField(attribute.Name.LocalName, attribute.Value, depth));
                }
            }
        }
    }

    private static void
    EmitAttributes(
        XElement element,
        List<DecodedField> output,
        int depth,
        string? excludedAttribute)
    {
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name.LocalName == excludedAttribute)
            {
                continue;
            }

            output.Add(NewField(attribute.Name.LocalName, attribute.Value, depth));
        }
    }

    private static (string Label, string? ExcludedAttribute)
    GetContainerLabel(
        XElement element,
        List<XAttribute> attributes)
    {
        foreach (var candidate in new[] { "name", "id", "type", "value" })
        {
            var attribute = attributes.FirstOrDefault(a => a.Name.LocalName == candidate);

            if (attribute != null)
            {
                return ($"{element.Name.LocalName} ({attribute.Value})", candidate);
            }
        }

        return (element.Name.LocalName, null);
    }

    private static string
    FormatExtras(
        List<XAttribute> attributes,
        params string[] exclude) =>
        string.Join(
            ", ",
            attributes.Where(a => !exclude.Contains(a.Name.LocalName)).Select(a => $"{a.Name.LocalName}={a.Value}"));

    private static DecodedField
    NewField(
        string name,
        string value,
        int depth) =>
        new()
        {
            Name = name,
            Value = value,
            Type = "",
            SizeBits = 0,
            OffsetBytes = 0,
            OffsetBits = 0,
            Depth = depth
        };
}
