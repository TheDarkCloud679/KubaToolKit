using Amazon;
using Amazon.CloudWatch;
using Amazon.CloudWatch.Model;
using Amazon.EC2;
using Amazon.EC2.Model;
using Amazon.RDS;
using Amazon.RDS.Model;
using Amazon.Runtime.CredentialManagement;
using KubaToolKit.Modules.Dashboard.Models;
using KubaToolKit.Shared.Services;

namespace KubaToolKit.Modules.Dashboard;

public class DashboardService
{
    private Amazon.Runtime.AWSCredentials
        GetCredentials(
            string profile)
    {
        var chain =
            new CredentialProfileStoreChain();

        if (!chain.TryGetAWSCredentials(
                profile,
                out var credentials))
        {
            throw new Exception(
                $"Unable to load AWS profile '{profile}'");
        }

        return credentials;
    }

    public async Task<List<RdsMetricItem>>
    GetRdsMetrics(
        string profile,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Logger.Debug($"DashboardService: loading RDS instances (profile '{profile}').");

        var credentials =
            GetCredentials(profile);

        using var rdsClient =
            new AmazonRDSClient(
                credentials,
                RegionEndpoint.EUWest3);

        using var cloudWatchClient =
            new AmazonCloudWatchClient(
                credentials,
                RegionEndpoint.EUWest3);

        var instances =
            new List<DBInstance>();

        string? marker = null;

        do
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            var response =
                await rdsClient.DescribeDBInstancesAsync(
                    new DescribeDBInstancesRequest
                    {
                        Marker = marker
                    });

            if (response.DBInstances != null)
            {
                instances.AddRange(
                    response.DBInstances);
            }

            marker = response.Marker;
        }
        while (!string.IsNullOrEmpty(marker));

        var orderedInstances =
            instances
                .OrderBy(x => x.DBInstanceIdentifier)
                .ToList();

        int processed = 0;

        // One instance's two CloudWatch calls (CPU + connections) already
        // run together; fanning the instances out too, instead of
        // awaiting them one at a time, is what actually keeps a refresh
        // fast as the instance count grows.
        var tasks =
            orderedInstances
                .Select(async instance =>
                {
                    cancellationToken
                        .ThrowIfCancellationRequested();

                    var dimensions = new List<Dimension>
                    {
                        new Dimension
                        {
                            Name = "DBInstanceIdentifier",
                            Value = instance.DBInstanceIdentifier
                        }
                    };

                    var cpuTask =
                        GetLatestMetricValue(
                            cloudWatchClient,
                            "AWS/RDS",
                            "CPUUtilization",
                            dimensions,
                            cancellationToken);

                    var connectionsTask =
                        GetLatestMetricValue(
                            cloudWatchClient,
                            "AWS/RDS",
                            "DatabaseConnections",
                            dimensions,
                            cancellationToken);

                    await Task.WhenAll(cpuTask, connectionsTask);

                    var tags =
                        instance.TagList
                        ?? new List<Amazon.RDS.Model.Tag>();

                    var item =
                        new RdsMetricItem
                        {
                            Identifier = instance.DBInstanceIdentifier,
                            Engine = instance.Engine,
                            Status = instance.DBInstanceStatus,
                            CpuPercent = cpuTask.Result,
                            DatabaseConnections = connectionsTask.Result,

                            AutoStart =
                                FindTagValue(
                                    tags,
                                    "auto-start",
                                    "autostart",
                                    "auto_start")
                                ?? "—",

                            AutoStop =
                                FindTagValue(
                                    tags,
                                    "auto-stop",
                                    "autostop",
                                    "auto_stop")
                                ?? "—"
                        };

                    Interlocked.Increment(ref processed);

                    progress?.Report(
                        (int)(processed * 100.0
                            / Math.Max(1, orderedInstances.Count)));

                    return item;
                })
                .ToList();

        var results =
            (await Task.WhenAll(tasks)).ToList();

        Logger.Info($"DashboardService: {results.Count} RDS instance(s) loaded.");

        return results;
    }

    private async Task<double?>
    GetLatestMetricValue(
        AmazonCloudWatchClient client,
        string @namespace,
        string metricName,
        List<Dimension> dimensions,
        CancellationToken cancellationToken)
    {
        var now =
            DateTime.UtcNow;

        var response =
            await client.GetMetricStatisticsAsync(
                new GetMetricStatisticsRequest
                {
                    Namespace = @namespace,
                    MetricName = metricName,
                    Dimensions = dimensions,
                    StartTime = now.AddMinutes(-15),
                    EndTime = now,
                    Period = 300,
                    Statistics = new List<string> { "Average" }
                },
                cancellationToken);

        if (response.Datapoints == null
            || response.Datapoints.Count == 0)
        {
            return null;
        }

        return response.Datapoints
            .OrderByDescending(x => x.Timestamp)
            .First()
            .Average;
    }

    public async Task<List<(DateTime Timestamp, double Value)>>
    GetMetricHistory(
        string profile,
        string @namespace,
        string metricName,
        List<Dimension> dimensions,
        DateTime startTimeUtc,
        DateTime endTimeUtc,
        CancellationToken cancellationToken = default)
    {
        var credentials =
            GetCredentials(profile);

        using var client =
            new AmazonCloudWatchClient(
                credentials,
                RegionEndpoint.EUWest3);

        var response =
            await client.GetMetricStatisticsAsync(
                new GetMetricStatisticsRequest
                {
                    Namespace = @namespace,
                    MetricName = metricName,
                    Dimensions = dimensions,
                    StartTime = startTimeUtc,
                    EndTime = endTimeUtc,
                    Period = ComputePeriodSeconds(endTimeUtc - startTimeUtc),
                    Statistics = new List<string> { "Average" }
                },
                cancellationToken);

        if (response.Datapoints == null)
        {
            return new List<(DateTime, double)>();
        }

        return response.Datapoints
            .Where(x => x.Timestamp.HasValue && x.Average.HasValue)
            .OrderBy(x => x.Timestamp!.Value)
            .Select(x => (x.Timestamp!.Value, x.Average!.Value))
            .ToList();
    }

    public async Task<List<Ec2MetricItem>>
    GetEc2Instances(
        string profile,
        CancellationToken cancellationToken = default)
    {
        Logger.Debug($"DashboardService: loading EC2 instances (profile '{profile}').");

        var credentials =
            GetCredentials(profile);

        using var client =
            new AmazonEC2Client(
                credentials,
                RegionEndpoint.EUWest3);

        using var cloudWatchClient =
            new AmazonCloudWatchClient(
                credentials,
                RegionEndpoint.EUWest3);

        var items =
            new List<Ec2MetricItem>();

        string? nextToken = null;

        do
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            var response =
                await client.DescribeInstancesAsync(
                    new DescribeInstancesRequest
                    {
                        NextToken = nextToken
                    },
                    cancellationToken);

            if (response.Reservations != null)
            {
                foreach (var reservation in response.Reservations)
                {
                    if (reservation.Instances == null)
                    {
                        continue;
                    }

                    foreach (var instance in reservation.Instances)
                    {
                        var stateName =
                            instance.State?.Name?.Value
                            ?? "";

                        if (stateName == "terminated")
                        {
                            continue;
                        }

                        var tags =
                            instance.Tags
                            ?? new List<Amazon.EC2.Model.Tag>();

                        items.Add(
                            new Ec2MetricItem
                            {
                                InstanceId = instance.InstanceId,

                                Name =
                                    FindTagValue(tags, "Name")
                                    ?? instance.InstanceId,

                                InstanceType =
                                    instance.InstanceType?.Value
                                    ?? "",

                                State = stateName,

                                AutoStart =
                                    FindTagValue(
                                        tags,
                                        "auto-start",
                                        "autostart",
                                        "auto_start")
                                    ?? "—",

                                AutoStop =
                                    FindTagValue(
                                        tags,
                                        "auto-stop",
                                        "autostop",
                                        "auto_stop")
                                    ?? "—"
                            });
                    }
                }
            }

            nextToken = response.NextToken;
        }
        while (!string.IsNullOrEmpty(nextToken));

        // Unlike disk/memory, CPU is a default EC2 metric -- always
        // published under this one fixed name, no CloudWatch Agent
        // required -- so it's fetched directly rather than via a
        // name-matching scan. Done as its own pass (once every instance
        // is known) so all instances' CPU calls run together instead of
        // one at a time between DescribeInstances pages.
        var cpuTasks =
            items
                .Select(item =>
                    GetLatestMetricValue(
                        cloudWatchClient,
                        "AWS/EC2",
                        "CPUUtilization",
                        new List<Dimension>
                        {
                            new Dimension
                            {
                                Name = "InstanceId",
                                Value = item.InstanceId
                            }
                        },
                        cancellationToken))
                .ToList();

        var cpuValues =
            await Task.WhenAll(cpuTasks);

        for (int i = 0; i < items.Count; i++)
        {
            items[i].CpuPercent = cpuValues[i];
        }

        Logger.Info($"DashboardService: {items.Count} EC2 instance(s) loaded.");

        return items
            .OrderBy(x => x.Name)
            .ToList();
    }

    // Metric names that represent disk space usage, seen across different
    // CloudWatch Agent builds/OSes/configs -- the classic JSON-based agent
    // publishes "disk_used_percent" (used %), while an OTel-based agent
    // (common for Windows, since it reads Performance Counters) is often
    // set up with a custom namespace and a renamed metric such as
    // "DiskFreeSpace%" (free %, needs inverting) instead. Anything with
    // "disk" and ("used"/"free"/"space") in the name is treated as a
    // candidate; "disk time"/"utilization" metrics are I/O activity, not
    // space, and are deliberately excluded by not matching that filter.
    private static bool
    LooksLikeDiskSpaceMetric(
        string metricName) =>
        metricName.Contains("disk", StringComparison.OrdinalIgnoreCase)
        && (metricName.Contains("used", StringComparison.OrdinalIgnoreCase)
            || metricName.Contains("free", StringComparison.OrdinalIgnoreCase)
            || metricName.Contains("space", StringComparison.OrdinalIgnoreCase));

    // Same agent-build/OS/config uncertainty as disk space applies to
    // memory -- EC2 doesn't expose RAM usage as a default metric (unlike
    // CPU), only the CloudWatch Agent publishes it, under a name that
    // varies just as much: the classic JSON agent uses "mem_used_percent",
    // an OTel-based one (Windows) may expose "MemoryAvailable%" (needs
    // inverting) under a renamed metric/namespace instead.
    private static bool
    LooksLikeMemoryMetric(
        string metricName) =>
        metricName.Contains("mem", StringComparison.OrdinalIgnoreCase)
        && (metricName.Contains("used", StringComparison.OrdinalIgnoreCase)
            || metricName.Contains("free", StringComparison.OrdinalIgnoreCase)
            || metricName.Contains("available", StringComparison.OrdinalIgnoreCase)
            || metricName.Contains("utilization", StringComparison.OrdinalIgnoreCase)
            || metricName.Contains("percent", StringComparison.OrdinalIgnoreCase));

    /// Worst (highest used %) mount point and highest reported RAM usage
    /// found per instance. Neither disk space nor memory is published
    /// under one fixed namespace/metric name/dimension set -- it depends
    /// entirely on how each box's CloudWatch agent is configured (classic
    /// JSON agent vs. a customized OTel-based one, different namespaces,
    /// renamed metrics...) -- so instead of assuming one, every metric
    /// CloudWatch has for that instance is pulled once and filtered by
    /// name for each. An instance without the agent installed simply
    /// yields no entry in the corresponding dictionary.
    public async Task<(Dictionary<string, double> Disk, Dictionary<string, double> Memory)>
    GetEc2DiskAndMemoryUsage(
        string profile,
        IReadOnlyList<Ec2MetricItem> instances,
        CancellationToken cancellationToken = default)
    {
        Logger.Debug($"DashboardService: scanning disk/memory usage for {instances.Count} EC2 instance(s) (profile '{profile}').");

        var credentials =
            GetCredentials(profile);

        using var client =
            new AmazonCloudWatchClient(
                credentials,
                RegionEndpoint.EUWest3);

        var scanTasks =
            instances
                .Select(instance =>
                    ScanInstanceDiskAndMemory(
                        client,
                        instance.InstanceId,
                        cancellationToken))
                .ToList();

        var scanResults =
            await Task.WhenAll(scanTasks);

        var disk =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        var memory =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var result in scanResults)
        {
            if (result.Disk.HasValue)
            {
                disk[result.InstanceId] = result.Disk.Value;
            }

            if (result.Memory.HasValue)
            {
                memory[result.InstanceId] = result.Memory.Value;
            }
        }

        Logger.Info($"DashboardService: disk usage found for {disk.Count}, memory usage found for {memory.Count}, of {instances.Count} instance(s) checked.");

        return (disk, memory);
    }

    private async Task<(string InstanceId, double? Disk, double? Memory)>
    ScanInstanceDiskAndMemory(
        AmazonCloudWatchClient client,
        string instanceId,
        CancellationToken cancellationToken)
    {
        var instanceMetrics =
            new List<Amazon.CloudWatch.Model.Metric>();

        string? nextToken = null;

        do
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            var response =
                await client.ListMetricsAsync(
                    new ListMetricsRequest
                    {
                        // No Namespace/MetricName filter: this instance's
                        // metrics could be under any namespace, and the
                        // agent may have renamed the metric entirely.
                        Dimensions = new List<DimensionFilter>
                        {
                            new DimensionFilter
                            {
                                Name = "InstanceId",
                                Value = instanceId
                            }
                        },
                        NextToken = nextToken
                    },
                    cancellationToken);

            if (response.Metrics != null)
            {
                instanceMetrics.AddRange(response.Metrics);
            }

            nextToken = response.NextToken;
        }
        while (!string.IsNullOrEmpty(nextToken));

        var diskMetrics =
            instanceMetrics
                .Where(m => LooksLikeDiskSpaceMetric(m.MetricName))
                .ToList();

        var memoryMetrics =
            instanceMetrics
                .Where(m => LooksLikeMemoryMetric(m.MetricName))
                .ToList();

        var diskValuesTask =
            Task.WhenAll(
                diskMetrics.Select(m =>
                    GetLatestMetricValue(
                        client,
                        m.Namespace,
                        m.MetricName,
                        m.Dimensions ?? new List<Dimension>(),
                        cancellationToken)));

        var memoryValuesTask =
            Task.WhenAll(
                memoryMetrics.Select(m =>
                    GetLatestMetricValue(
                        client,
                        m.Namespace,
                        m.MetricName,
                        m.Dimensions ?? new List<Dimension>(),
                        cancellationToken)));

        await Task.WhenAll(diskValuesTask, memoryValuesTask);

        var worstDisk =
            WorstMetricPercent(
                diskMetrics,
                diskValuesTask.Result,
                metricName => metricName.Contains("free", StringComparison.OrdinalIgnoreCase));

        var worstMemory =
            WorstMetricPercent(
                memoryMetrics,
                memoryValuesTask.Result,
                metricName =>
                    metricName.Contains("free", StringComparison.OrdinalIgnoreCase)
                    || metricName.Contains("available", StringComparison.OrdinalIgnoreCase));

        return (instanceId, worstDisk, worstMemory);
    }

    private static double?
    WorstMetricPercent(
        IReadOnlyList<Amazon.CloudWatch.Model.Metric> metrics,
        IReadOnlyList<double?> values,
        Func<string, bool> isInvertedMetric)
    {
        double? worst = null;

        for (int i = 0; i < metrics.Count; i++)
        {
            if (!values[i].HasValue)
            {
                continue;
            }

            var usedPercent =
                Math.Clamp(
                    isInvertedMetric(metrics[i].MetricName) ? 100 - values[i]!.Value : values[i]!.Value,
                    0,
                    100);

            if (!worst.HasValue || usedPercent > worst.Value)
            {
                worst = usedPercent;
            }
        }

        return worst;
    }

    private string?
    FindTagValue(
        List<Amazon.EC2.Model.Tag> tags,
        params string[] keyVariants)
    {
        foreach (var variant in keyVariants)
        {
            var match =
                tags.FirstOrDefault(t =>
                    string.Equals(
                        t.Key,
                        variant,
                        StringComparison.OrdinalIgnoreCase));

            if (match != null)
            {
                return match.Value;
            }
        }

        return null;
    }

    private string?
    FindTagValue(
        List<Amazon.RDS.Model.Tag> tags,
        params string[] keyVariants)
    {
        foreach (var variant in keyVariants)
        {
            var match =
                tags.FirstOrDefault(t =>
                    string.Equals(
                        t.Key,
                        variant,
                        StringComparison.OrdinalIgnoreCase));

            if (match != null)
            {
                return match.Value;
            }
        }

        return null;
    }

    private int
    ComputePeriodSeconds(
        TimeSpan duration)
    {
        const int TargetPoints = 60;

        double rawSeconds =
            duration.TotalSeconds / TargetPoints;

        int period =
            (int)(Math.Ceiling(rawSeconds / 60.0) * 60);

        return Math.Max(60, period);
    }
}
