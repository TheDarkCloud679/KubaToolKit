using KubaToolKit.Shared.Services;
using System.Windows.Media;

namespace KubaToolKit.Modules.Dashboard.Models;

public class Ec2MetricItem
{
    public string InstanceId { get; set; } = "";
    public string Name { get; set; } = "";
    public string InstanceType { get; set; } = "";
    public string State { get; set; } = "";
    public string AutoStart { get; set; } = "—";
    public string AutoStop { get; set; } = "—";

    public double? CpuPercent { get; set; }

    public string CpuDisplay =>
        CpuPercent.HasValue
            ? $"{CpuPercent.Value:F0} %"
            : "—";

    private double? CpuRatio =>
        CpuPercent.HasValue ? CpuPercent.Value / 100.0 : (double?)null;

    public double CpuBarPercent =>
        Math.Clamp((CpuRatio ?? 0) * 100, 0, 100);

    public Brush? CpuBackground =>
        MetricColorHelper.GetLoadBrush(CpuRatio);

    public Brush? CpuAccentBrush =>
        MetricColorHelper.GetLoadAccentBrush(CpuRatio);

    // The worst mount point found for this instance's disk usage.
    public double? DiskPercent { get; set; }

    public string DiskDisplay =>
        DiskPercent.HasValue
            ? $"{DiskPercent.Value:F0} %"
            : "—";

    private double? DiskRatio =>
        DiskPercent.HasValue ? DiskPercent.Value / 100.0 : (double?)null;

    public double DiskBarPercent =>
        Math.Clamp((DiskRatio ?? 0) * 100, 0, 100);

    public Brush? DiskBackground =>
        MetricColorHelper.GetLoadBrush(DiskRatio);

    public Brush? DiskAccentBrush =>
        MetricColorHelper.GetLoadAccentBrush(DiskRatio);

    // RAM usage, only available for instances running the CloudWatch
    // Agent -- null here means the agent isn't installed/configured,
    // same as DiskPercent above.
    public double? MemoryPercent { get; set; }

    public string MemoryDisplay =>
        MemoryPercent.HasValue
            ? $"{MemoryPercent.Value:F0} %"
            : "—";

    private double? MemoryRatio =>
        MemoryPercent.HasValue ? MemoryPercent.Value / 100.0 : (double?)null;

    public double MemoryBarPercent =>
        Math.Clamp((MemoryRatio ?? 0) * 100, 0, 100);

    public Brush? MemoryBackground =>
        MetricColorHelper.GetLoadBrush(MemoryRatio);

    public Brush? MemoryAccentBrush =>
        MetricColorHelper.GetLoadAccentBrush(MemoryRatio);

    public Brush? StateBackground =>
        MetricColorHelper.GetStatusBrush(State);

    public Brush? StateAccentBrush =>
        MetricColorHelper.GetStatusAccentBrush(State);
}
