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

        var results =
            new List<RdsMetricItem>();

        int processed = 0;

        foreach (var instance
                 in instances.OrderBy(x => x.DBInstanceIdentifier))
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            processed++;

            progress?.Report(
                (int)(processed * 100.0
                    / Math.Max(1, instances.Count)));

            var dimensions = new List<Dimension>
            {
                new Dimension
                {
                    Name = "DBInstanceIdentifier",
                    Value = instance.DBInstanceIdentifier
                }
            };

            var cpu =
                await GetLatestMetricValue(
                    cloudWatchClient,
                    "AWS/RDS",
                    "CPUUtilization",
                    dimensions,
                    cancellationToken);

            var connections =
                await GetLatestMetricValue(
                    cloudWatchClient,
                    "AWS/RDS",
                    "DatabaseConnections",
                    dimensions,
                    cancellationToken);

            var tags =
                instance.TagList
                ?? new List<Amazon.RDS.Model.Tag>();

            results.Add(
                new RdsMetricItem
                {
                    Identifier = instance.DBInstanceIdentifier,
                    Engine = instance.Engine,
                    Status = instance.DBInstanceStatus,
                    CpuPercent = cpu,
                    DatabaseConnections = connections,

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

                        // Unlike disk/memory, CPU is a default EC2 metric --
                        // always published under this one fixed name, no
                        // CloudWatch Agent required -- so it's fetched
                        // directly here rather than via a name-matching scan.
                        var cpu =
                            await GetLatestMetricValue(
                                cloudWatchClient,
                                "AWS/EC2",
                                "CPUUtilization",
                                new List<Dimension>
                                {
                                    new Dimension
                                    {
                                        Name = "InstanceId",
                                        Value = instance.InstanceId
                                    }
                                },
                                cancellationToken);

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
                                CpuPercent = cpu,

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

    /// Worst (highest used %) mount point found per instance. Disk space
    /// metrics aren't published under one fixed namespace/metric name/
    /// dimension set -- it depends entirely on how each box's CloudWatch
    /// agent is configured (classic JSON agent vs. a customized OTel-based
    /// one, different namespaces, renamed metrics...) -- so instead of
    /// assuming one, every metric CloudWatch has for that instance is
    /// pulled and filtered by name.
    public Task<Dictionary<string, double>>
    GetEc2DiskUsage(
        string profile,
        IReadOnlyList<Ec2MetricItem> instances,
        CancellationToken cancellationToken = default) =>
        GetWorstEc2MetricPercent(
            profile,
            instances,
            "disk",
            LooksLikeDiskSpaceMetric,
            metricName => metricName.Contains("free", StringComparison.OrdinalIgnoreCase),
            cancellationToken);

    /// Highest reported RAM usage % per instance, found the same way as
    /// disk space above (name-matched across every metric CloudWatch has
    /// for the instance, not one fixed namespace/name) since memory is
    /// published by the CloudWatch Agent under names that vary just as
    /// much. An instance without the agent installed simply yields no
    /// entry here, same as it does today for disk.
    public Task<Dictionary<string, double>>
    GetEc2MemoryUsage(
        string profile,
        IReadOnlyList<Ec2MetricItem> instances,
        CancellationToken cancellationToken = default) =>
        GetWorstEc2MetricPercent(
            profile,
            instances,
            "memory",
            LooksLikeMemoryMetric,
            metricName =>
                metricName.Contains("free", StringComparison.OrdinalIgnoreCase)
                || metricName.Contains("available", StringComparison.OrdinalIgnoreCase),
            cancellationToken);

    private async Task<Dictionary<string, double>>
    GetWorstEc2MetricPercent(
        string profile,
        IReadOnlyList<Ec2MetricItem> instances,
        string metricKindForLogging,
        Func<string, bool> looksLikeTargetMetric,
        Func<string, bool> isInvertedMetric,
        CancellationToken cancellationToken)
    {
        Logger.Debug($"DashboardService: scanning {metricKindForLogging} usage for {instances.Count} EC2 instance(s) (profile '{profile}').");

        var credentials =
            GetCredentials(profile);

        using var client =
            new AmazonCloudWatchClient(
                credentials,
                RegionEndpoint.EUWest3);

        var worstByInstance =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var instance in instances)
        {
            cancellationToken
                .ThrowIfCancellationRequested();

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
                                    Value = instance.InstanceId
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

            var matchingMetrics =
                instanceMetrics
                    .Where(m => looksLikeTargetMetric(m.MetricName))
                    .ToList();

            foreach (var metric in matchingMetrics)
            {
                cancellationToken
                    .ThrowIfCancellationRequested();

                var value =
                    await GetLatestMetricValue(
                        client,
                        metric.Namespace,
                        metric.MetricName,
                        metric.Dimensions ?? new List<Dimension>(),
                        cancellationToken);

                if (!value.HasValue)
                {
                    continue;
                }

                var usedPercent =
                    Math.Clamp(
                        isInvertedMetric(metric.MetricName) ? 100 - value.Value : value.Value,
                        0,
                        100);

                if (!worstByInstance.TryGetValue(instance.InstanceId, out var worst)
                    || usedPercent > worst)
                {
                    worstByInstance[instance.InstanceId] = usedPercent;
                }
            }
        }

        Logger.Info($"DashboardService: {metricKindForLogging} usage found for {worstByInstance.Count} of {instances.Count} instance(s) checked.");

        return worstByInstance;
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
