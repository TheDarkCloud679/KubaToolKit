using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using KubaToolKit.Modules.Interpreter.Tables.Decoding;

namespace KubaToolKit.Modules.Interpreter.Config;

// Same idea as ConfigXmlCardBuilder, for json: an object's property
// becomes a field (or, if its own value is a non-empty object/array, a
// nested card one level deeper); an array of scalars collapses into one
// joined field, an array of objects becomes one numbered card per
// entry (labeled by that entry's own name/id/type/value property, if
// it has one, same as a container xml element would be).
public static class ConfigJsonCardBuilder
{
    private static readonly JsonDocumentOptions ParseOptions =
        new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static List<DecodedField>?
    TryBuild(
        string filePath)
    {
        JsonNode? root;

        try
        {
            root = JsonNode.Parse(File.ReadAllText(filePath), documentOptions: ParseOptions);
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

        switch (root)
        {
            case JsonObject rootObject:
                foreach (var (key, value) in rootObject)
                {
                    EmitProperty(key, value, fields, 0);
                }

                break;

            case JsonArray rootArray:
                EmitArray("value", rootArray, fields, 0);

                break;

            default:
                fields.Add(NewField("value", FormatScalar(root), 0));

                break;
        }

        return fields;
    }

    private static void
    EmitProperty(
        string key,
        JsonNode? value,
        List<DecodedField> output,
        int depth)
    {
        switch (value)
        {
            case null:
                output.Add(NewField(key, "", depth));

                break;

            case JsonObject { Count: > 0 } childObject:
                var (label, excludedKey) = GetObjectLabel(key, childObject);

                output.Add(NewField(label, "", depth));

                foreach (var (childKey, childValue) in childObject)
                {
                    if (childKey == excludedKey)
                    {
                        continue;
                    }

                    EmitProperty(childKey, childValue, output, depth + 1);
                }

                break;

            case JsonObject:
                output.Add(NewField(key, "{}", depth));

                break;

            case JsonArray { Count: > 0 } childArray:
                EmitArray(key, childArray, output, depth);

                break;

            case JsonArray:
                output.Add(NewField(key, "[]", depth));

                break;

            default:
                output.Add(NewField(key, FormatScalar(value), depth));

                break;
        }
    }

    private static void
    EmitArray(
        string key,
        JsonArray array,
        List<DecodedField> output,
        int depth)
    {
        if (array.All(e => e is null or JsonValue))
        {
            output.Add(NewField(key, string.Join(", ", array.Select(e => e == null ? "" : FormatScalar(e))), depth));

            return;
        }

        var index = 0;

        foreach (var element in array)
        {
            switch (element)
            {
                case JsonObject itemObject:
                    var (label, excludedKey) = GetObjectLabel($"{key}[{index}]", itemObject);

                    output.Add(NewField(label, "", depth));

                    foreach (var (childKey, childValue) in itemObject)
                    {
                        if (childKey == excludedKey)
                        {
                            continue;
                        }

                        EmitProperty(childKey, childValue, output, depth + 1);
                    }

                    break;

                case JsonArray nestedArray:
                    output.Add(NewField($"{key}[{index}]", "", depth));
                    EmitArray("item", nestedArray, output, depth + 1);

                    break;

                default:
                    output.Add(NewField($"{key}[{index}]", element == null ? "" : FormatScalar(element), depth));

                    break;
            }

            index++;
        }
    }

    private static (string Label, string? ExcludedKey)
    GetObjectLabel(
        string fallbackKey,
        JsonObject obj)
    {
        foreach (var candidate in new[] { "name", "id", "type", "value" })
        {
            if (obj.TryGetPropertyValue(candidate, out var node) && node is JsonValue value)
            {
                return ($"{fallbackKey} ({FormatScalar(value)})", candidate);
            }
        }

        return (fallbackKey, null);
    }

    private static string
    FormatScalar(
        JsonNode node) =>
        node.ToString();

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
