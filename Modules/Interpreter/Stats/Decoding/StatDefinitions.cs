using System.Xml.Linq;

namespace KubaToolKit.Modules.Interpreter.Stats.Decoding;

// Everything loaded from VisuStat's own config (stat2.xml and everything
// it imports): the byte-level record switch, the type catalog, and the
// value-label lists -- some global, some scoped to a device "config"
// (EMB/DAT/PDC/TPVS/IPM), since the same list name can mean different
// things on different equipment.
public class StatDefinitions
{
    public required XElement RecordSwitch { get; init; }

    public required Dictionary<string, StatType> Types { get; init; }

    public required Dictionary<string, Dictionary<string, string>> GlobalLists { get; init; }

    public required Dictionary<string, Dictionary<string, string>> ConfigLists { get; init; }

    public Dictionary<string, string>?
    FindList(
        string name,
        string config)
    {
        if (ConfigLists.TryGetValue($"{config}|{name}", out var scoped))
        {
            return scoped;
        }

        return GlobalLists.GetValueOrDefault(name);
    }
}
