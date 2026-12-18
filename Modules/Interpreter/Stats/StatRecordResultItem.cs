using KubaToolKit.Modules.Interpreter.Stats.Decoding;

namespace KubaToolKit.Modules.Interpreter.Stats;

// One row in the results index -- one per decoded RECORD (a stat file
// is a back-to-back stream of many records, unlike Tables where one
// file is one record), so a file's records can be browsed on demand
// instead of merging every record's fields into a single huge list.
public class StatRecordResultItem
{
    public required string FileName { get; init; }

    public required StatRecordResult Record { get; init; }

    public string SummaryText =>
        $"#{Record.Index}  {Record.Description}";

    public string StatusText =>
        $"@{Record.OffsetBytes} -- 0x{Record.HeaderValue:X2} -- {Record.Fields.Count} value(s)";
}
