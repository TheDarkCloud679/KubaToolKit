namespace KubaToolKit.Modules.Interpreter.Stats.Decoding;

public enum StatTypeKind
{
    Num,
    Str,
    Date,
    Buffer
}

// One entry from VisuStat's own types.xml (name -> byte length, encoding,
// display format). "motorola" encoding means big-endian, matching every
// multi-byte field observed in a real VisuStat stat file.
public class StatType
{
    public required string Name { get; init; }

    public required StatTypeKind Kind { get; init; }

    public int LengthBytes { get; init; }

    public bool BigEndian { get; init; }

    public string Format { get; init; } = "";

    public bool IsSigned =>
        Name.StartsWith('s') && Name.Length > 1 && char.IsDigit(Name[1]);

    public bool IsChar =>
        Format == "%c";

    public bool IsHex =>
        Format.Contains('X');
}
