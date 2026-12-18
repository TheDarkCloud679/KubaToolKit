namespace KubaToolKit.Modules.Interpreter.Stats.Decoding;

public class StatRecordResult
{
    public required int Index { get; init; }

    public required long HeaderValue { get; init; }

    public required string Description { get; init; }

    public required long OffsetBytes { get; init; }

    public required IReadOnlyList<Tables.Decoding.DecodedField> Fields { get; init; }
}

public class StatFileDecodeResult
{
    public required bool Success { get; init; }

    public string? ErrorMessage { get; init; }

    public IReadOnlyList<StatRecordResult> Records { get; init; } = [];

    public IReadOnlyList<string> Notes { get; init; } = [];

    public static StatFileDecodeResult
    Failure(
        string message) =>
        new() { Success = false, ErrorMessage = message };
}
