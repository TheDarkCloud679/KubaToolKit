namespace KubaToolKit.Shared.Services;

// VisuStat's own config root (e.g. stat2.xml), and which device "config"
// (EMB/DAT/PDC/TPVS/IPM) to read value-label lists for -- the same list
// name (e.g. "alarme") can carry different codes per device.
public class StatSettings
{
    public string DefinitionsRootPath { get; set; } = "";

    public string Config { get; set; } = "EMB";
}
