namespace KubaToolKit.Modules.Interpreter.Stats.Decoding;

// A simple forward-only cursor over a stat file's raw bytes -- every
// field in this format is byte-aligned (no sub-byte cursor needed,
// unlike Tables' bit-packed records), so this is just a position index.
public class StatReader
{
    private readonly byte[] _bytes;

    public StatReader(
        byte[] bytes)
    {
        _bytes = bytes;
    }

    public int Position { get; private set; }

    public int Remaining =>
        _bytes.Length - Position;

    public byte[]
    ReadBytes(
        int count)
    {
        count = Math.Max(0, Math.Min(count, Remaining));

        var result = new byte[count];

        Array.Copy(_bytes, Position, result, 0, count);

        Position += count;

        return result;
    }

    public long
    ReadNumber(
        StatType type)
    {
        var raw = ReadBytes(type.LengthBytes);

        if (raw.Length == 0)
        {
            return 0;
        }

        if (!type.BigEndian)
        {
            Array.Reverse(raw);
        }

        long value = 0;

        foreach (var b in raw)
        {
            value = (value << 8) | b;
        }

        if (type.IsSigned && raw.Length is > 0 and < 8)
        {
            var signBit = 1L << (raw.Length * 8 - 1);

            if ((value & signBit) != 0)
            {
                value -= 1L << (raw.Length * 8);
            }
        }

        return value;
    }
}
