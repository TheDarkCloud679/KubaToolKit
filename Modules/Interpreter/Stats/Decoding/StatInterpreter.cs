using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KubaToolKit.Modules.Interpreter.Tables.Decoding;

namespace KubaToolKit.Modules.Interpreter.Stats.Decoding;

// Decodes a VisuStat stat file: a back-to-back stream of records, each
// starting with a 1-byte header that a <switch name="entete"> dispatches
// to one <case> (one per record type -- alarm, sale, validation...).
// Byte layout is driven entirely by <field>/<group>/<bitmap>/<buffer>/
// <image>/<repeat>/<switch> (<if>/<error>/<increment>/<set>/<list_def>
// are VisuStat's own counters and error annotations -- they don't
// consume bytes, so they're skipped here; this interpreter only decodes
// field values, it doesn't reproduce VisuStat's statistics/error counts).
public static class StatInterpreter
{
    private const int MaxRecordsPerFile = 200_000;

    public static StatFileDecodeResult
    Decode(
        byte[] bytes,
        StatDefinitions definitions,
        string config)
    {
        var records = new List<StatRecordResult>();
        var notes = new List<string>();
        var reader = new StatReader(bytes);
        var index = 0;

        var headerType = ResolveType(definitions, (string?)definitions.RecordSwitch.Attribute("type") ?? "u8");

        while (reader.Remaining > 0)
        {
            if (++index > MaxRecordsPerFile)
            {
                notes.Add($"Stopped after {MaxRecordsPerFile} records -- the file may not be a VisuStat stat file, or decoding went out of sync.");

                break;
            }

            var offset = reader.Position;
            var headerValue = reader.ReadNumber(headerType);

            var caseElement =
                definitions.RecordSwitch.Elements("case")
                    .FirstOrDefault(c => (long?)c.Attribute("value") == headerValue);

            var body = caseElement ?? definitions.RecordSwitch.Element("default");

            var description =
                (string?)caseElement?.Attribute("description")
                ?? (string?)body?.Attribute("description")
                ?? "Unknown record";

            var memo = new Dictionary<string, long>();
            var fields = new List<DecodedField>();

            if (body != null)
            {
                try
                {
                    DecodeNodes(body.Elements(), reader, definitions, config, memo, fields, 0);
                    RelabelTopLevelBitmap(fields, description);
                }
                catch (Exception ex)
                {
                    notes.Add($"Record #{index} (0x{headerValue:X2} @ offset {offset}): {ex.Message} -- stopped decoding this file at this point.");

                    records.Add(
                        new StatRecordResult
                        {
                            Index = index,
                            HeaderValue = headerValue,
                            Description = description,
                            OffsetBytes = offset,
                            Fields = fields
                        });

                    break;
                }
            }
            else
            {
                notes.Add($"Record #{index}: unknown header 0x{headerValue:X2} at offset {offset} -- no <case> and no <default> for it, stopped decoding.");

                break;
            }

            records.Add(
                new StatRecordResult
                {
                    Index = index,
                    HeaderValue = headerValue,
                    Description = description,
                    OffsetBytes = offset,
                    Fields = fields
                });
        }

        return new StatFileDecodeResult { Success = true, Records = records, Notes = notes };
    }

    private static void
    DecodeNodes(
        IEnumerable<XElement> nodes,
        StatReader reader,
        StatDefinitions definitions,
        string config,
        Dictionary<string, long> memo,
        List<DecodedField> output,
        int depth)
    {
        foreach (var node in nodes)
        {
            switch (node.Name.LocalName)
            {
                case "field":
                    DecodeField(node, reader, definitions, config, memo, output, depth);
                    break;

                case "group":
                    DecodeNodes(node.Elements(), reader, definitions, config, memo, output, depth);
                    break;

                case "bitmap":
                    DecodeBitmap(node, reader, definitions, config, memo, output, depth);
                    break;

                case "buffer":
                case "image":
                    DecodeBuffer(node, reader, definitions, memo, output, depth);
                    break;

                case "repeat":
                    DecodeRepeat(node, reader, definitions, config, memo, output, depth);
                    break;

                case "switch":
                    DecodeInnerSwitch(node, reader, definitions, config, memo, output, depth);
                    break;

                default:
                    // <if>, <error>, <increment>, <decrement>, <set>,
                    // <list_def> -- VisuStat's own counters/error
                    // annotations, no bytes of their own.
                    break;
            }
        }
    }

    private static void
    DecodeField(
        XElement node,
        StatReader reader,
        StatDefinitions definitions,
        string config,
        Dictionary<string, long> memo,
        List<DecodedField> output,
        int depth)
    {
        var name = CleanName((string?)node.Attribute("name"));
        var typeName = (string?)node.Attribute("type") ?? "u8";
        var type = ResolveType(definitions, typeName);
        var offset = reader.Position;

        var bitfields = node.Elements("bitfield").ToList();

        if (type.Kind == StatTypeKind.Date)
        {
            var dateBytes = reader.ReadBytes(type.LengthBytes);

            output.Add(
                new DecodedField
                {
                    Name = name,
                    Value = FormatDate(dateBytes),
                    Type = typeName,
                    SizeBits = type.LengthBytes * 8,
                    OffsetBytes = offset,
                    OffsetBits = 0,
                    Depth = depth
                });

            return;
        }

        if (type.Kind == StatTypeKind.Str)
        {
            var strBytes = reader.ReadBytes(type.LengthBytes);

            output.Add(
                new DecodedField
                {
                    Name = name,
                    Value = DecodeAscii(strBytes).TrimEnd('\0', ' '),
                    Type = typeName,
                    SizeBits = type.LengthBytes * 8,
                    OffsetBytes = offset,
                    OffsetBits = 0,
                    Depth = depth
                });

            return;
        }

        var raw = reader.ReadNumber(type);

        StoreMemo(node, memo, raw);

        if (bitfields.Count > 0)
        {
            // First-listed bitfield is the LEAST-significant chunk (the
            // opposite order from a bitmap's own bit numbering) --
            // verified against a real file, where the alternative had a
            // buffer's memo-driven length overrunning its own repeat's
            // declared byte budget.
            var shift = 0;

            foreach (var bitfield in bitfields)
            {
                var bitLength = (int?)bitfield.Attribute("len") ?? 1;

                var mask = (1L << bitLength) - 1;
                var value = (raw >> shift) & mask;

                StoreMemo(bitfield, memo, value);

                output.Add(
                    new DecodedField
                    {
                        Name = CleanName((string?)bitfield.Attribute("name")),
                        Value = FormatValue(value, type, GetList(bitfield, definitions, config)),
                        Type = $"{bitLength} bit(s)",
                        SizeBits = bitLength,
                        OffsetBytes = offset,
                        OffsetBits = shift,
                        Depth = depth
                    });

                shift += bitLength;
            }

            return;
        }

        output.Add(
            new DecodedField
            {
                Name = name,
                Value = FormatValue(raw, type, GetList(node, definitions, config)),
                Type = typeName,
                SizeBits = type.LengthBytes * 8,
                OffsetBytes = offset,
                OffsetBits = 0,
                Depth = depth
            });
    }

    private static void
    DecodeBitmap(
        XElement node,
        StatReader reader,
        StatDefinitions definitions,
        string config,
        Dictionary<string, long> memo,
        List<DecodedField> output,
        int depth)
    {
        var typeName = (string?)node.Attribute("type") ?? "hexa8";
        var type = ResolveType(definitions, typeName);
        var offset = reader.Position;
        var bitmapValue = reader.ReadNumber(type);

        output.Add(
            new DecodedField
            {
                Name = CleanName((string?)node.Attribute("name"), "Bitmap"),
                Value = $"0x{bitmapValue:X}",
                Type = typeName,
                SizeBits = type.LengthBytes * 8,
                OffsetBytes = offset,
                OffsetBits = 0,
                Depth = depth
            });

        var children = node.Elements().Where(IsLayoutNode).ToList();

        for (var i = 0; i < children.Count; i++)
        {
            if ((bitmapValue & (1L << i)) == 0)
            {
                continue;
            }

            DecodeNodes([children[i]], reader, definitions, config, memo, output, depth + 1);
        }
    }

    private static void
    DecodeBuffer(
        XElement node,
        StatReader reader,
        StatDefinitions definitions,
        Dictionary<string, long> memo,
        List<DecodedField> output,
        int depth)
    {
        var typeName = (string?)node.Attribute("type") ?? "buff_char";
        var type = ResolveType(definitions, typeName);
        var length = (int)ResolveLength(node, memo);
        var offset = reader.Position;
        var raw = reader.ReadBytes(Math.Max(0, length));

        var value =
            typeName switch
            {
                "buff_char" => DecodeAscii(raw),
                "buff_hexa" => Convert.ToHexString(raw),
                "buff_deci" => string.Join(" ", raw.Select(b => b.ToString())),
                _ => Convert.ToHexString(raw)
            };

        output.Add(
            new DecodedField
            {
                Name = CleanName((string?)node.Attribute("name")),
                Value = value,
                Type = typeName,
                SizeBits = raw.Length * 8,
                OffsetBytes = offset,
                OffsetBits = 0,
                Depth = depth
            });

        _ = type;
    }

    private static void
    DecodeRepeat(
        XElement node,
        StatReader reader,
        StatDefinitions definitions,
        string config,
        Dictionary<string, long> memo,
        List<DecodedField> output,
        int depth)
    {
        var totalLength = ResolveLength(node, memo);
        var startPosition = reader.Position;
        var name = CleanName((string?)node.Attribute("name"), "repeat");
        var iteration = 0;

        while (totalLength > 0 && (reader.Position - startPosition) < totalLength && reader.Remaining > 0)
        {
            var before = reader.Position;

            output.Add(
                new DecodedField
                {
                    Name = $"{name}[{iteration}]",
                    Value = "",
                    Type = "repeat",
                    SizeBits = 0,
                    OffsetBytes = reader.Position,
                    OffsetBits = 0,
                    Depth = depth
                });

            DecodeNodes(node.Elements(), reader, definitions, config, memo, output, depth + 1);

            if (reader.Position == before)
            {
                break;
            }

            iteration++;
        }
    }

    private static void
    DecodeInnerSwitch(
        XElement node,
        StatReader reader,
        StatDefinitions definitions,
        string config,
        Dictionary<string, long> memo,
        List<DecodedField> output,
        int depth)
    {
        var typeName = (string?)node.Attribute("type") ?? "u8";
        var type = ResolveType(definitions, typeName);
        var offset = reader.Position;
        var value = reader.ReadNumber(type);

        var caseElement =
            node.Elements("case").FirstOrDefault(c => (long?)c.Attribute("value") == value);

        var body = caseElement ?? node.Element("default");

        output.Add(
            new DecodedField
            {
                Name = CleanName((string?)node.Attribute("name")),
                Value = FormatValue(value, type, GetList(node, definitions, config)),
                Type = typeName,
                SizeBits = type.LengthBytes * 8,
                OffsetBytes = offset,
                OffsetBits = 0,
                Depth = depth
            });

        if (body != null)
        {
            DecodeNodes(body.Elements(), reader, definitions, config, memo, output, depth + 1);
        }
    }

    // The top-level <bitmap> (every record's own optional-fields block)
    // is always just named "Bitmap" in VisuStat's own config -- its raw
    // hex value means nothing to a reader, and the record's own type
    // (already known at this point) is a far more useful label for the
    // card it becomes in Cards view.
    private static void
    RelabelTopLevelBitmap(
        List<DecodedField> fields,
        string description)
    {
        var index = fields.FindIndex(f => f.Depth == 0 && f.Name == "Bitmap");

        if (index < 0)
        {
            return;
        }

        var original = fields[index];

        fields[index] =
            new DecodedField
            {
                Name = description,
                Value = "",
                Type = original.Type,
                SizeBits = original.SizeBits,
                OffsetBytes = original.OffsetBytes,
                OffsetBits = original.OffsetBits,
                Depth = original.Depth
            };
    }

    // VisuStat's own field names sometimes carry a "->"/"-->" prefix as
    // a hand-written hint that the field belongs to whatever precedes
    // it (e.g. "-> Taille attribut" following "Attribut", or "--> Taille"
    // following "Champ modifié") -- meaningful in a flat printout, just
    // visual noise once the same nesting is already shown by Cards'
    // own indentation/sections.
    private static readonly Regex ArrowPrefixPattern = new(@"^-+>\s*", RegexOptions.Compiled);

    private static string
    CleanName(
        string? rawName,
        string fallback = "-")
    {
        var name = ArrowPrefixPattern.Replace((rawName ?? fallback).TrimStart(), "");

        return name.Length > 0 ? name : fallback;
    }

    private static bool
    IsLayoutNode(
        XElement element) =>
        element.Name.LocalName is "field" or "group" or "bitmap" or "buffer" or "image" or "repeat" or "switch";

    private static void
    StoreMemo(
        XElement node,
        Dictionary<string, long> memo,
        long value)
    {
        var memoName = (string?)node.Attribute("memo");

        if (string.IsNullOrEmpty(memoName))
        {
            return;
        }

        // "tailleChampImage" is a size CLASS (0 means 1 byte, 1 means 2
        // bytes...), unlike every other size-like list/field in this
        // format (including the near-identically-named
        // "tailleChampImage2", and "Taille attribut" with no list at
        // all), which are the real byte count already -- verified
        // against a real file, where this specific list needed the +1
        // for a following buffer's length to come out byte-accurate.
        var listName = (string?)node.Attribute("list") ?? (string?)node.Attribute("optional_list");

        memo[memoName] = listName == "tailleChampImage" ? value + 1 : value;
    }

    private static long
    ResolveLength(
        XElement node,
        Dictionary<string, long> memo)
    {
        var lenAttribute = (string?)node.Attribute("len") ?? "0";

        if (long.TryParse(lenAttribute, out var literal))
        {
            return literal;
        }

        return memo.GetValueOrDefault(lenAttribute, 0);
    }

    private static Dictionary<string, string>?
    GetList(
        XElement node,
        StatDefinitions definitions,
        string config)
    {
        var listName = (string?)node.Attribute("list") ?? (string?)node.Attribute("optional_list");

        return listName != null ? definitions.FindList(listName, config) : null;
    }

    private static StatType
    ResolveType(
        StatDefinitions definitions,
        string typeName) =>
        definitions.Types.GetValueOrDefault(typeName)
        ?? new StatType { Name = typeName, Kind = StatTypeKind.Num, LengthBytes = 1, Format = "%u" };

    private static string
    FormatValue(
        long value,
        StatType type,
        Dictionary<string, string>? list)
    {
        var formatted =
            type.IsChar ? ((char)value).ToString()
            : type.IsHex ? $"0x{value:X}"
            : value.ToString();

        if (list != null && list.TryGetValue(value.ToString(), out var label))
        {
            return $"{formatted} ({label})";
        }

        return formatted;
    }

    private static string
    DecodeAscii(
        byte[] bytes)
    {
        var builder = new StringBuilder(bytes.Length);

        foreach (var b in bytes)
        {
            builder.Append(b is >= 0x20 and < 0x7F ? (char)b : '.');
        }

        return builder.ToString();
    }

    // VisuStat's own "date"/"date2" types: 1 byte each for day, month,
    // a 2-digit year, and (date only) hour and minute -- verified
    // against a real stat file, where this reproduced its own recorded
    // date exactly.
    private static string
    FormatDate(
        byte[] bytes)
    {
        if (bytes.Length < 3)
        {
            return Convert.ToHexString(bytes);
        }

        var day = bytes[0];
        var month = bytes[1];
        var year = 2000 + bytes[2];

        if (bytes.Length >= 5)
        {
            return $"{day:D2}/{month:D2}/{year} {bytes[3]:D2}:{bytes[4]:D2}";
        }

        return $"{day:D2}/{month:D2}/{year}";
    }
}
