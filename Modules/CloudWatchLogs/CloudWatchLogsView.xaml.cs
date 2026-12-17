using KubaToolKit.Modules.CloudWatchLogs.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace KubaToolKit.Modules.CloudWatchLogs;

public partial class CloudWatchLogsView
    : UserControl
{
    private readonly CloudWatchService _cloudWatchService = new();
    private ObservableCollection<LogGroupNode> _logGroupTree = new();

    // What LogGroupsTreeView is actually bound to -- always this same
    // instance, never swapped for a different collection/reference.
    // Filtering clears and repopulates it instead, which sidesteps any
    // WPF quirk around an ItemsControl's ItemsSource being reassigned to
    // a different collection type live.
    private readonly ObservableCollection<LogGroupNode> _logGroupDisplayItems = new();

    // Filtering is debounced instead of running on every keystroke --
    // rebuilding the display list touches every log group in the account
    // (can be thousands), so doing that on each character typed froze the
    // UI repeatedly while typing a search term.
    private readonly DispatcherTimer _logGroupFilterDebounceTimer =
        new() { Interval = TimeSpan.FromMilliseconds(200) };
    private List<string> _allLogGroups = new();
    private List<LogGroupCategory> _logGroupCategories = new();
    private CancellationTokenSource? _searchCancellation;
    private string? _currentProfile;
    private string _currentSearchText = "";

    private const double QueryEditorLineHeight = 20;
    private const double QueryEditorMinHeight = 36;
    private const double QueryEditorMaxHeight = 420;

    // Star weights for LogGroups/Results when Log Groups is expanded, so
    // they split available height (50/50 by default, splitter-adjustable)
    // instead of Log Groups being pinned to a fixed pixel size. Same
    // pattern as the Dashboard's RDS/EC2 sections.
    private double _logGroupsStarWeight = 1;
    private double _resultsStarWeight = 1;

    private bool _rowAnimationRunning;
    private DateTime _rowAnimationStart;
    private static readonly TimeSpan RowAnimationDuration = TimeSpan.FromSeconds(0.45);
    private static readonly CubicEase RowAnimationEase = new() { EasingMode = EasingMode.EaseOut };
    private double _rowAnimationFromLogGroups;
    private double _rowAnimationToLogGroups;
    private double _rowAnimationFromResults;
    private double _rowAnimationToResults;

    private bool _debugModeEnabled;

    // Log Groups gets priority (fills the available height) while there's
    // nothing to show in Results yet -- no point reserving half the
    // window for an empty results list before a search has ever run.
    private bool _hasResults;

    public CloudWatchLogsView()
    {
        InitializeComponent();
        LoadLogGroupCategories();
        UpdateSectionRows();

        QueryEditorTextBox.TextChanged +=
            (_, _) => ResizeQueryEditorToFitContent();

        _logGroupFilterDebounceTimer.Tick +=
            (_, _) =>
            {
                _logGroupFilterDebounceTimer.Stop();
                RefreshLogGroupDisplay();
            };
    }

    private void
    LogGroupsExpander_ExpandedCollapsed(
        object sender,
        RoutedEventArgs e)
    {
        CaptureStarWeights();
        AnimateSectionRows();
    }

    // Reads back whatever ratio the two rows currently hold, but only
    // while both are genuinely still Star/Star (i.e. Log Groups was
    // expanded just before this toggle) -- otherwise Results is the
    // degenerate "Log Groups collapsed, full height" Star(1) and would
    // overwrite a real user-dragged ratio with junk.
    private void
    CaptureStarWeights()
    {
        if (LogGroupsRow.Height.IsStar && ResultsRow.Height.IsStar)
        {
            _logGroupsStarWeight = LogGroupsRow.Height.Value;
            _resultsStarWeight = ResultsRow.Height.Value;
        }
    }

    private void
    UpdateSectionRows()
    {
        if (LogGroupsRow == null
            || ResultsRow == null
            || LogGroupsExpander == null
            || LogGroupSplitter == null)
        {
            return;
        }

        bool logGroupsExpanded = LogGroupsExpander.IsExpanded;

        if (!logGroupsExpanded)
        {
            LogGroupsRow.Height = GridLength.Auto;
            ResultsRow.Height = new GridLength(1, GridUnitType.Star);
        }
        else if (!_hasResults)
        {
            LogGroupsRow.Height = new GridLength(1, GridUnitType.Star);
            ResultsRow.Height = GridLength.Auto;
        }
        else
        {
            LogGroupsRow.Height = new GridLength(_logGroupsStarWeight, GridUnitType.Star);
            ResultsRow.Height = new GridLength(_resultsStarWeight, GridUnitType.Star);
        }

        LogGroupSplitter.IsEnabled = logGroupsExpanded && _hasResults;
    }

    // RowDefinition.Height (GridLength) isn't itself animatable, and with
    // LogGroups/Results sharing one Grid, toggling Log Groups changes
    // both rows' target size at once. Both get measured and animated
    // together via absolute pixel heights driven from a single shared
    // CompositionTarget.Rendering tick -- see the Dashboard's
    // AnimateSectionRows for why this is safer than animating each row's
    // MaxHeight independently (two Star rows can momentarily both get
    // capped below their fair share at once, which reads as the section
    // snapping back small instead of settling at 50/50).
    private void
    AnimateSectionRows()
    {
        if (LogGroupsRow == null
            || ResultsRow == null
            || LogGroupsExpander == null
            || LogGroupSplitter == null)
        {
            return;
        }

        var oldLogGroupsHeight = LogGroupsRow.ActualHeight;
        var oldResultsHeight = ResultsRow.ActualHeight;

        UpdateSectionRows();

        LogGroupsRow.MaxHeight = double.PositiveInfinity;
        ResultsRow.MaxHeight = double.PositiveInfinity;

        UpdateLayout();

        var targetLogGroupsHeight = LogGroupsRow.ActualHeight;
        var targetResultsHeight = ResultsRow.ActualHeight;

        if (Math.Abs(oldLogGroupsHeight - targetLogGroupsHeight) < 0.5
            && Math.Abs(oldResultsHeight - targetResultsHeight) < 0.5)
        {
            return;
        }

        _rowAnimationFromLogGroups = oldLogGroupsHeight;
        _rowAnimationToLogGroups = targetLogGroupsHeight;
        _rowAnimationFromResults = oldResultsHeight;
        _rowAnimationToResults = targetResultsHeight;
        _rowAnimationStart = DateTime.UtcNow;

        LogGroupsRow.Height = new GridLength(Math.Max(0, oldLogGroupsHeight));
        ResultsRow.Height = new GridLength(Math.Max(0, oldResultsHeight));

        if (!_rowAnimationRunning)
        {
            _rowAnimationRunning = true;
            CompositionTarget.Rendering += OnRowAnimationTick;
        }
    }

    private void
    OnRowAnimationTick(
        object? sender,
        EventArgs e)
    {
        var elapsed = (DateTime.UtcNow - _rowAnimationStart).TotalSeconds;
        var t = Math.Clamp(elapsed / RowAnimationDuration.TotalSeconds, 0, 1);
        var eased = RowAnimationEase.Ease(t);

        var logGroupsHeight = _rowAnimationFromLogGroups + (_rowAnimationToLogGroups - _rowAnimationFromLogGroups) * eased;
        var resultsHeight = _rowAnimationFromResults + (_rowAnimationToResults - _rowAnimationFromResults) * eased;

        LogGroupsRow.Height = new GridLength(Math.Max(0, logGroupsHeight));
        ResultsRow.Height = new GridLength(Math.Max(0, resultsHeight));

        if (t < 1)
        {
            return;
        }

        CompositionTarget.Rendering -= OnRowAnimationTick;
        _rowAnimationRunning = false;

        LogGroupsRow.MaxHeight = double.PositiveInfinity;
        ResultsRow.MaxHeight = double.PositiveInfinity;

        UpdateSectionRows();
    }

    // Driven by the Debug mode toggle now living in the Shell's shared
    // date-range row (only shown while CloudWatch is the active module).
    public void
    SetDebugModeVisible(
        bool visible)
    {
        _debugModeEnabled = visible;

        DebugModePanel.Visibility =
            visible ? Visibility.Visible : Visibility.Collapsed;

        if (!visible)
        {
            return;
        }

        try
        {
            QueryEditorTextBox.Text =
                _cloudWatchService
                    .BuildQuery(
                        _currentSearchText);

            Dispatcher.InvokeAsync(() =>
            {
                ApplyCloudWatchSyntaxHighlighting();
                ResizeQueryEditorToFitContent();
            });
        }
        catch
        {
        }
    }

    /// Reads the Shell-owned date/time range controls at the moment a custom query is run.
    public Func<(DateTime? StartDate, string StartTime, DateTime? EndDate, string EndTime)>? GetDateRange { get; set; }

    public bool IsSearchRunning => _searchCancellation != null;

    public void CancelSearch()
    {
        _searchCancellation?.Cancel();
    }

    private void
    LoadLogGroupCategories()
    {
        try
        {
            var filePath =
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "loggroup-categories.json");

            if (!File.Exists(
                    filePath))
            {
                return;
            }

            var json =
                File.ReadAllText(
                    filePath);

            _logGroupCategories =
                JsonSerializer
                    .Deserialize<
                        List<LogGroupCategory>>(
                        json)
                ?? new();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Category loading error");
        }
    }

    public async Task
        LoadLogGroupsAsync(string? profile)
    {
        _currentProfile = profile;

        try
        {
            if (string.IsNullOrWhiteSpace(
                    profile))
            { return; }

            _allLogGroups =
                await _cloudWatchService
                    .GetLogGroups(
                        profile);
            BuildLogGroupTree(_allLogGroups);

            RefreshLogGroupDisplay();
        }
        catch (Exception ex)
        {
            if (AwsSsoService.IsSsoExpired(ex))
            {
                Logger.Debug("CloudWatchLogsView: SSO session expired, attempting reconnection.");

                var success =
                    await AwsSsoService.Login();

                if (success)
                {
                    await LoadLogGroupsAsync(profile);
                    return;
                }
            }

            Logger.Error(
                $"CloudWatchLogsView: failed to load log groups (profile '{profile}').",
                ex);

            AppMessageBox.Show(
                ex.ToString(),
                "Log groups loading error");
        }
    }

    private void
SearchAllLogsCheckBox_Changed(
    object sender,
    RoutedEventArgs e)
    {
        bool searchAll =
            SearchAllLogsCheckBox
                ?.IsChecked
            == true;

        LogGroupsTreeView.IsEnabled =
            !searchAll;

        foreach (var node in _logGroupTree)
        {
            node.IsChecked = searchAll;
        }
    }

    public async Task
    RunSearchAsync(
        string profile,
        string searchText,
        DateTime? startDate,
        string startTime,
        DateTime? endDate,
        string endTime)
    {
        _currentProfile = profile;
        _currentSearchText = searchText;

        Logger.Debug(
            $"CloudWatchLogsView: search '{searchText}' (profile '{profile}', {startDate:yyyy-MM-dd} {startTime} -> {endDate:yyyy-MM-dd} {endTime}).");

        try
        {
            SearchProgressBar.Value =
                0;

            ProgressTextBlock.Text =
                "Searching CloudWatch...";

            List<string>
                selectedLogGroups;

            if (SearchAllLogsCheckBox
                ?.IsChecked == true)
            {
                selectedLogGroups =
                    new();
            }
            else
            {
                selectedLogGroups =
                    GetSelectedLogGroups(
                        _logGroupTree);
            }

            var progress =
                new Progress<int>(
                    percent =>
                    {
                        SearchProgressBar.Value =
                            percent;

                        ProgressTextBlock.Text =
                            $"Searching... {percent}%";
                    });

            _searchCancellation =
                new CancellationTokenSource();

            var results =
                await _cloudWatchService
                    .SearchLogs(
                        profile,
                        searchText,
                        startDate,
                        startTime,
                        endDate,
                        endTime,
                        selectedLogGroups,
                        progress,
                        null,
                        _searchCancellation
                            .Token);

            Logger.Info(
                $"CloudWatchLogsView: search '{searchText}' completed, {results.Count} result(s).");

            DisplayResults(
                results);
        }
        catch (OperationCanceledException)
        {
            Logger.Debug("CloudWatchLogsView: search cancelled.");

            ProgressTextBlock.Text =
                "Search cancelled";

            SearchProgressBar.Value =
                0;
        }
        catch (Exception ex)
        {
            if (AwsSsoService.IsSsoExpired(ex))
            {
                Logger.Debug("CloudWatchLogsView: SSO session expired, attempting reconnection.");

                var success =
                    await AwsSsoService.Login();

                if (success)
                {
                    await RunSearchAsync(profile, searchText, startDate, startTime, endDate, endTime);
                    return;
                }
            }

            Logger.Error($"CloudWatchLogsView: search '{searchText}' failed.", ex);

            AppMessageBox.Show(ex.ToString(), "Search error");
        }
        finally
        {
            _searchCancellation = null;
        }
    }

    private List<string>
   GetSelectedLogGroups(
       IEnumerable<LogGroupNode> nodes)
    {
        var result =
            new List<string>();

        foreach (var node
                 in nodes)
        {
            if (node.IsChecked
                &&
                node.IsLeaf
                &&
                !string.IsNullOrWhiteSpace(
                    node.FullPath))
            {
                result.Add(
                    node.FullPath);
            }

            result.AddRange(
                GetSelectedLogGroups(
                    node.Children));
        }

        return result;
    }

    public async Task
        UseCustomQueryAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(
                    QueryEditorTextBox.Text))
            {
                AppMessageBox.Show(
                    "No custom query.");

                return;
            }

            if (string.IsNullOrWhiteSpace(
                    _currentProfile))
            {
                AppMessageBox.Show(
                    "Please select an AWS profile");

                return;
            }

            SearchProgressBar.Value =
                0;

            ProgressTextBlock.Text =
                "Executing custom query...";

            List<string>
    selectedLogGroups;

            if (SearchAllLogsCheckBox
                ?.IsChecked == true)
            {
                selectedLogGroups =
                    new();
            }
            else
            {
                selectedLogGroups =
                    GetSelectedLogGroups(
                        _logGroupTree);
            }

            var progress =
                new Progress<int>(
                    percent =>
                    {
                        SearchProgressBar.Value =
                            percent;

                        ProgressTextBlock.Text =
                            $"Searching... {percent}%";
                    });

            var (startDate, startTime, endDate, endTime) =
                GetDateRange?.Invoke()
                ?? (DateTime.Today, "00:00", DateTime.Today.AddDays(1), "00:00");

            var results =
                await _cloudWatchService
                    .SearchLogs(
                        _currentProfile,
                        _currentSearchText,
                        startDate,
                        startTime,
                        endDate,
                        endTime,
                        selectedLogGroups,
                        progress,
                        QueryEditorTextBox.Text);

            DisplayResults(
                results);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Custom query error");
        }
    }

    private async void
        UseCustomQuery_Click(
            object sender,
            RoutedEventArgs e)
    {
        await UseCustomQueryAsync();
    }

    private void
    LogsDataGrid_DoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        try
        {
            if (sender
                is not DataGrid dataGrid)
            {
                return;
            }

            if (dataGrid.SelectedItem
                is not LogEntry selectedLog)
            {
                return;
            }

            // Deferred past the double-click's mouse-up: opening the window
            // synchronously while that input is still being processed lets
            // Windows mistake it for a drag on the new window, which
            // immediately minimizes it (a known WPF double-click gotcha).
            Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                new Action(() =>
                {
                    var separatorIndex =
                        selectedLog.LogGroup.IndexOf(':');

                    var logGroupSubtitle =
                        separatorIndex >= 0
                            ? selectedLog.LogGroup[(separatorIndex + 1)..]
                            : selectedLog.LogGroup;

                    var viewer =
                        new JsonViewerWindow(
                            selectedLog.Message,
                            logGroupSubtitle);

                    viewer.Show();
                }));
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Viewer error");
        }
    }

    private void
    ResizeQueryEditorToFitContent()
    {
        int lineCount =
            Math.Max(
                1,
                QueryEditorTextBox.Document.LineCount);

        double desiredHeight =
            Math.Clamp(
                lineCount * QueryEditorLineHeight + 16,
                QueryEditorMinHeight,
                QueryEditorMaxHeight);

        QueryEditorTextBox.Height =
            desiredHeight;
    }

    private void
        PreviewQuery_Click(
            object sender,
            RoutedEventArgs e)
    {
        try
        {
            QueryEditorTextBox.Text =
                _cloudWatchService
                    .BuildQuery(
                        _currentSearchText);

            Dispatcher.InvokeAsync(() =>
            {
                ApplyCloudWatchSyntaxHighlighting();
                ResizeQueryEditorToFitContent();
            });
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Preview query error");
        }
    }

    private void
        CopyQuery_Click(
            object sender,
            RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(
                QueryEditorTextBox.Text);

            AppMessageBox.Show(
                "Query copied.");
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Copy error");
        }
    }

    private void
    DisplayResults(
        List<LogEntry> results)
    {
        var groupedResults =
            results
                .GroupBy(x =>
                    x.LogGroup)
                .OrderBy(x =>
                    x.Key)
                .Select(g =>
                    new LogGroupResult
                    {
                        LogGroup =
                            g.Key,

                        Count =
                            g.Count(),

                        Logs =
                            new ObservableCollection<LogEntry>(
                                g.OrderByDescending(
                                    x => x.Timestamp))
                    })
                .ToList();

        LogsGroupedItemsControl
            .ItemsSource =
                groupedResults;

        SearchProgressBar.Value =
            0;

        ProgressTextBlock.Text =
            $"Done ({results.Count} results)";

        CaptureStarWeights();

        _hasResults = groupedResults.Count > 0;

        SetDownloadButtonsEnabled(_hasResults);
        SelectedGroupsCountText.Text = "";

        AnimateSectionRows();
    }

    // ===================================================================
    // Bulk download -- same idea as S3 Explorer's multi-file Download:
    // save the matched logs locally instead of only reading them on
    // screen. Same Single file / Per entry choice at two scopes: across
    // every group currently shown, or selected (DownloadSingleFileButton/
    // DownloadPerEntryButton above the results), and per group, scoped to
    // just the one group under a given Expander
    // (DownloadGroupSingleFileButton/DownloadGroupPerEntryButton,
    // per-instance in the DataTemplate).
    // ===================================================================

    private CancellationTokenSource? _exportCancellation;

    // Only reopens Explorer if it's been a while since the last download
    // -- without this, downloading several log groups back to back (or
    // clicking a group's own Download right after the bulk one) popped a
    // fresh window every single time, on top of the same folder already
    // open from the previous download. Static, not per-view-instance, so
    // it holds even if the module gets recreated when switching tabs.
    private static DateTime? _lastDownloadFolderOpenedUtc;
    private static readonly TimeSpan ReopenDownloadFolderAfter = TimeSpan.FromMinutes(10);

    // Each group's header carries its own checkbox (LogGroupResult.IsSelected)
    // -- with at least one checked, the two bulk buttons below limit
    // themselves to just the checked group(s), same idea as S3 Explorer's
    // grid selection driving its own Download button. With none checked,
    // they fall back to every group currently shown, same as before this
    // was added.
    private List<LogGroupResult>?
    GetGroupsForBulkDownload()
    {
        if (LogsGroupedItemsControl.ItemsSource is not List<LogGroupResult> groups || groups.Count == 0)
        {
            return null;
        }

        var selected = groups.Where(group => group.IsSelected).ToList();

        return selected.Count > 0 ? selected : groups;
    }

    private void
    GroupSelectionCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (LogsGroupedItemsControl.ItemsSource is not List<LogGroupResult> groups)
        {
            return;
        }

        var selectedCount = groups.Count(group => group.IsSelected);

        SelectedGroupsCountText.Text =
            selectedCount switch
            {
                0 => "",
                1 => "1 group selected",
                _ => $"{selectedCount} groups selected"
            };
    }

    private void
    DownloadSingleFileButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var groups = GetGroupsForBulkDownload();

        if (groups == null)
        {
            return;
        }

        _ = ExportLogGroupsAsync(groups, singleFile: true);
    }

    private void
    DownloadPerEntryButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var groups = GetGroupsForBulkDownload();

        if (groups == null)
        {
            return;
        }

        _ = ExportLogGroupsAsync(groups, singleFile: false);
    }

    // Each group's own header carries the same Single file / Per entry
    // choice as the bulk buttons above, just scoped to that one group --
    // same two Click handlers pattern, only the group list passed down
    // differs (always exactly one group, read off the sender's Tag).
    private void
    DownloadGroupSingleFileButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: LogGroupResult group })
        {
            return;
        }

        _ = ExportLogGroupsAsync(new List<LogGroupResult> { group }, singleFile: true);
    }

    private void
    DownloadGroupPerEntryButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: LogGroupResult group })
        {
            return;
        }

        _ = ExportLogGroupsAsync(new List<LogGroupResult> { group }, singleFile: false);
    }

    private async Task
    ExportLogGroupsAsync(
        List<LogGroupResult> groups,
        bool singleFile)
    {
        if (_exportCancellation != null)
        {
            return;
        }

        SetDownloadButtonsEnabled(false);

        try
        {
            _exportCancellation = new CancellationTokenSource();

            // One stable folder for every CloudWatch log download, ever --
            // not a fresh dated subfolder each time, which used to scatter
            // past downloads across dozens of folders with nothing to
            // browse them together by. Each download still gets a unique
            // name within it (timestamp + group), so repeat downloads
            // never collide or overwrite an earlier one.
            var rootFolder =
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads",
                    "KubaToolKit",
                    "CloudWatchLogs");

            Directory.CreateDirectory(rootFolder);

            var downloadLabel = BuildDownloadLabel(groups);

            string resultPath;

            if (singleFile)
            {
                resultPath = await ExportAsSingleFileAsync(groups, rootFolder, downloadLabel, _exportCancellation.Token);
            }
            else
            {
                resultPath = await ExportAsOneFilePerEntryAsync(groups, rootFolder, downloadLabel, _exportCancellation.Token);
            }

            SearchProgressBar.Value = 0;

            Logger.Debug($"CloudWatchLogsView: log download finished -- {resultPath}");

            var sinceLastOpen = DateTime.UtcNow - (_lastDownloadFolderOpenedUtc ?? DateTime.MinValue);

            if (sinceLastOpen > ReopenDownloadFolderAfter)
            {
                // Opens the shared root, not the specific file/subfolder
                // just written -- every past download lives in there too,
                // which is the whole point of no longer scattering them
                // across a fresh dated folder each time.
                Process.Start(new ProcessStartInfo { FileName = rootFolder, UseShellExecute = true });

                _lastDownloadFolderOpenedUtc = DateTime.UtcNow;
            }
        }
        catch (OperationCanceledException)
        {
            Logger.Debug("CloudWatchLogsView: log download cancelled.");

            ProgressTextBlock.Text = "Download cancelled";
            SearchProgressBar.Value = 0;
        }
        catch (Exception ex)
        {
            Logger.Error("CloudWatchLogsView: failed to download logs.", ex);

            AppMessageBox.Show(ex.ToString(), "Download error");
        }
        finally
        {
            _exportCancellation = null;

            SetDownloadButtonsEnabled(_hasResults);
        }
    }

    // One local file per individual log line, under a subfolder unique to
    // this download (named after the group, or the group count, plus a
    // timestamp -- so repeat downloads of the same group over time sit
    // side by side under the shared root instead of overwriting each
    // other) -- and one further subfolder per group inside that when more
    // than one group is involved, so their files can't collide with each
    // other either. Progress text is throttled to every few entries;
    // updating it on every single one would otherwise dominate the time
    // this takes when there are a lot of them.
    private async Task<string>
    ExportAsOneFilePerEntryAsync(
        List<LogGroupResult> groups,
        string rootFolder,
        string downloadLabel,
        CancellationToken cancellationToken)
    {
        var downloadFolder =
            MakeUniqueFolder(rootFolder, $"{downloadLabel}_{DateTime.Now:yyyy-MM-dd_HHmmss}");

        var totalEntries = groups.Sum(group => group.Logs.Count);
        var written = 0;

        foreach (var group in groups)
        {
            var displayName = LogGroupNameConverter.Strip(group.LogGroup);

            var groupFolder =
                groups.Count > 1
                    ? Path.Combine(downloadFolder, SanitizeFileName(displayName))
                    : downloadFolder;

            Directory.CreateDirectory(groupFolder);

            var entries = group.Logs.OrderBy(entry => entry.Timestamp).ToList();

            for (var i = 0; i < entries.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var entry = entries[i];

                written++;

                if (written % 10 == 0 || written == totalEntries)
                {
                    ProgressTextBlock.Text = $"Downloading {written}/{totalEntries}  •  {displayName}";
                    SearchProgressBar.Value = totalEntries == 0 ? 0 : written * 100.0 / totalEntries;
                }

                var fileName = $"{i + 1:D5}_{SanitizeFileName(entry.Timestamp)}.log";
                var filePath = Path.Combine(groupFolder, fileName);

                await File.WriteAllTextAsync(
                    filePath,
                    $"{entry.Timestamp}  {entry.Message}",
                    cancellationToken);
            }
        }

        ProgressTextBlock.Text = $"Downloaded {totalEntries} log(s) to {downloadFolder}";

        return downloadFolder;
    }

    // A single combined file, each group's lines under its own "====
    // <group> ====" header so the file stays readable without the
    // Expanders' own grouping to lean on. Named after the group (or the
    // group count) plus a timestamp, directly in the shared root -- no
    // subfolder needed for just one file, but still unique enough that
    // repeat downloads never overwrite an earlier one.
    private async Task<string>
    ExportAsSingleFileAsync(
        List<LogGroupResult> groups,
        string rootFolder,
        string downloadLabel,
        CancellationToken cancellationToken)
    {
        var filePath =
            MakeUniqueFilePath(rootFolder, $"{downloadLabel}_{DateTime.Now:yyyy-MM-dd_HHmmss}", ".log");

        await using var writer = new StreamWriter(filePath);

        var total = groups.Count;

        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var group = groups[i];
            var displayName = LogGroupNameConverter.Strip(group.LogGroup);

            ProgressTextBlock.Text = $"Downloading {i + 1}/{total}  •  {displayName}";
            SearchProgressBar.Value = (i + 1) * 100.0 / total;

            if (i > 0)
            {
                await writer.WriteLineAsync();
            }

            await writer.WriteLineAsync($"==== {displayName} ====");

            foreach (var line in FormatGroupLines(group))
            {
                cancellationToken.ThrowIfCancellationRequested();

                await writer.WriteLineAsync(line);
            }
        }

        await writer.FlushAsync();

        var totalLines = groups.Sum(group => group.Logs.Count);

        ProgressTextBlock.Text = $"Downloaded {totalLines} log(s) from {total} group(s) to {filePath}";

        return filePath;
    }

    private static IEnumerable<string>
    FormatGroupLines(
        LogGroupResult group) =>
        group.Logs
            .OrderBy(entry => entry.Timestamp)
            .Select(entry => $"{entry.Timestamp}  {entry.Message}");

    // "3 log groups" or a single group's own display name, sanitized --
    // what each download's unique file/folder name is built from, so it
    // reads as something meaningful rather than just a timestamp.
    private static string
    BuildDownloadLabel(
        List<LogGroupResult> groups) =>
        groups.Count == 1
            ? SanitizeFileName(LogGroupNameConverter.Strip(groups[0].LogGroup))
            : $"{groups.Count}-groups";

    private static string
    MakeUniqueFolder(
        string rootFolder,
        string baseName)
    {
        var folder = Path.Combine(rootFolder, baseName);
        var counter = 1;

        while (Directory.Exists(folder))
        {
            folder = Path.Combine(rootFolder, $"{baseName} ({++counter})");
        }

        Directory.CreateDirectory(folder);

        return folder;
    }

    private static string
    MakeUniqueFilePath(
        string folder,
        string baseName,
        string extension)
    {
        var filePath = Path.Combine(folder, baseName + extension);
        var counter = 1;

        while (File.Exists(filePath))
        {
            filePath = Path.Combine(folder, $"{baseName} ({++counter}){extension}");
        }

        return filePath;
    }

    private void
    SetDownloadButtonsEnabled(
        bool enabled)
    {
        DownloadSingleFileButton.IsEnabled = enabled;
        DownloadPerEntryButton.IsEnabled = enabled;
    }

    private static string
    SanitizeFileName(
        string name)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var sanitized = new string(name.Select(c => invalidChars.Contains(c) ? '_' : c).ToArray());

        return string.IsNullOrWhiteSpace(sanitized) ? "untitled" : sanitized;
    }

    public void
    OnSearchTextChanged(
        string searchText)
    {
        _currentSearchText =
            searchText;

        try
        {
            if (!_debugModeEnabled)
            {
                return;
            }

            QueryEditorTextBox.Text =
                _cloudWatchService
                    .BuildQuery(
                        searchText);

            Dispatcher.InvokeAsync(() =>
            {
                ApplyCloudWatchSyntaxHighlighting();
                ResizeQueryEditorToFitContent();
            });
        }
        catch
        {
        }
    }

    private void
       ApplyCloudWatchSyntaxHighlighting()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(
                    QueryEditorTextBox.Text))
            {
                return;
            }

            QueryEditorTextBox.SyntaxHighlighting =
                null;

            QueryEditorTextBox.TextArea
                .TextView
                .LineTransformers
                .Clear();

            QueryEditorTextBox.TextArea
                .TextView
                .LineTransformers
                .Add(
                    new CloudWatchColorizer());

            QueryEditorTextBox.TextArea
                .TextView
                .Redraw();
        }
        catch
        {
        }
    }

    private string?
    GetSubCategory(
        string logGroup)
    {
        var lower =
            logGroup
                .ToLower();

        if (lower.Contains(
                "proxy"))
        {
            return "Proxy";
        }

        if (lower.Contains(
                "alert"))
        {
            return "Alert";
        }

        if (lower.Contains(
                "postgresql"))
        {
            return "Core";
        }

        if (lower.Contains(
                "instance"))
        {
            return "Instance";
        }

        return null;
    }

    private void
BuildLogGroupTree(
    List<string> logGroups)
    {
        _logGroupTree.Clear();

        var categoryNodes =
            new Dictionary<
                string,
                LogGroupNode>();

        foreach (var category
                 in _logGroupCategories)
        {
            var categoryNode =
                new LogGroupNode
                {
                    Name =
                        category.Name,

                    FullPath =
                        category.Name
                };

            _logGroupTree.Add(
                categoryNode);

            categoryNodes[
                category.Name] =
                    categoryNode;
        }

        var uncategorized =
            new LogGroupNode
            {
                Name =
                    "Uncategorized",

                FullPath =
                    "Uncategorized"
            };

        _logGroupTree.Add(
            uncategorized);

        foreach (var logGroup
                 in logGroups
                     .OrderBy(x => x))
        {
            LogGroupNode?
                targetCategory =
                    null;

            LogGroupCategory?
                matchedCategoryConfig =
                    null;

            foreach (var category
                     in _logGroupCategories)
            {
                bool matched =
                    category.Patterns
                        .Any(pattern =>
                            logGroup.Contains(
                                pattern,
                                StringComparison
                                    .OrdinalIgnoreCase));

                if (!matched)
                {
                    continue;
                }

                matchedCategoryConfig =
                    category;

                targetCategory =
                    categoryNodes[
                        category.Name];

                break;
            }

            targetCategory
                ??=
                    uncategorized;

            var subCategory =
                GetSubCategory(
                    logGroup);

            LogGroupNode
                parentNode =
                    targetCategory;

            if (!string.IsNullOrWhiteSpace(
                    subCategory))
            {
                var subCategoryNode =
                    targetCategory
                        .Children
                        .FirstOrDefault(
                            x =>
                                x.Name
                                == subCategory);

                if (subCategoryNode
                    == null)
                {
                    subCategoryNode =
                        new LogGroupNode
                        {
                            Name =
                                subCategory,

                            FullPath =
                                subCategory
                        };

                    targetCategory
                        .Children
                        .Add(
                            subCategoryNode);
                }
                parentNode =
                    subCategoryNode;
            }

            var stageCategory =
                GetStageCategory(
                    logGroup);

            var stageNode =
                parentNode
                    .Children
                    .FirstOrDefault(
                        x =>
                            x.Name
                            == stageCategory);

            if (stageNode
                == null)
            {
                stageNode =
                    new LogGroupNode
                    {
                        Name =
                            stageCategory,

                        FullPath =
                            stageCategory
                    };

                parentNode
                    .Children
                    .Add(
                        stageNode);
            }

            // A category's own patterns (e.g. "Contract" under "Lambda",
            // configured in loggroup-categories.json) further split a
            // stage folder by domain -- a log group that matches none of
            // them just stays directly under the stage, same as before
            // this existed.
            var configSubCategory =
                matchedCategoryConfig
                    ?.SubCategories
                    .FirstOrDefault(sub =>
                        sub.Patterns
                            .Any(pattern =>
                                logGroup.Contains(
                                    pattern,
                                    StringComparison
                                        .OrdinalIgnoreCase)))
                    ?.Name;

            var leafParent =
                stageNode;

            if (!string.IsNullOrWhiteSpace(
                    configSubCategory))
            {
                var configSubCategoryNode =
                    stageNode
                        .Children
                        .FirstOrDefault(
                            x =>
                                x.Name
                                == configSubCategory);

                if (configSubCategoryNode
                    == null)
                {
                    configSubCategoryNode =
                        new LogGroupNode
                        {
                            Name =
                                configSubCategory,

                            FullPath =
                                configSubCategory
                        };

                    stageNode
                        .Children
                        .Add(
                            configSubCategoryNode);
                }

                leafParent =
                    configSubCategoryNode;
            }

            leafParent
                .Children
                .Add(
                    new LogGroupNode
                    {
                        Name =
                            logGroup,

                        FullPath =
                            logGroup,

                        IsLeaf =
                            true
                    });
        }

        SortLogGroupNodes(
            _logGroupTree);
    }

    // Nodes get added to the tree in whatever order their first matching
    // log group was encountered (logGroups is sorted by full log group
    // name, not by category/subcategory name), so without this an "Else"
    // bucket can easily end up above everything else instead of at the
    // bottom where it belongs as a catch-all. Sorted alphabetically at
    // every level, with any node named "Else" always pushed last.
    private static void
    SortLogGroupNodes(
        IList<LogGroupNode> nodes)
    {
        var sorted =
            nodes
                .OrderBy(
                    n =>
                        n.Name.Equals("Else", StringComparison.OrdinalIgnoreCase)
                            ? 1
                            : 0)
                .ThenBy(
                    n => n.Name,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();

        nodes.Clear();

        foreach (var node in sorted)
        {
            nodes.Add(node);

            if (node.Children.Count > 0)
            {
                SortLogGroupNodes(
                    node.Children);
            }
        }
    }

    private string
    GetStageCategory(
        string logGroup)
    {
        var match =
            Regex.Match(
                logGroup,
                @"-(a|b)(?=[\/\-]|$)",
                RegexOptions.IgnoreCase);

        if (match.Success)
        {
            return
                $"-{match.Groups[1]
                    .Value
                    .ToLower()}";
        }

        return "core";
    }

    private void
    LogGroupsTreeView_PreviewMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
    }

    private void
    LogGroupFilterTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        // Debounced -- see _logGroupFilterDebounceTimer.
        _logGroupFilterDebounceTimer.Stop();
        _logGroupFilterDebounceTimer.Start();
    }

    // Clears and repopulates _logGroupDisplayItems (the TreeView's one and
    // only ItemsSource, never swapped for a different collection) -- the
    // full tree when the filter box is empty, or a flat list of just the
    // matching leaf log groups otherwise. Detaches ItemsSource for the
    // actual Clear()/Add() calls so the TreeView rebuilds once when it's
    // reattached, instead of once per item -- with thousands of log
    // groups, letting it stay bound through the whole rebuild was the
    // main source of the UI freezing up while filtering.
    private void
    RefreshLogGroupDisplay()
    {
        var filterText =
            LogGroupFilterTextBox.Text.Trim();

        List<LogGroupNode> items;

        if (string.IsNullOrEmpty(filterText))
        {
            items = _logGroupTree.ToList();
        }
        else
        {
            items = new List<LogGroupNode>();

            CollectMatchingLeaves(_logGroupTree, filterText, items);
        }

        LogGroupsTreeView.ItemsSource = null;

        _logGroupDisplayItems.Clear();

        foreach (var node in items)
        {
            _logGroupDisplayItems.Add(node);
        }

        LogGroupsTreeView.ItemsSource = _logGroupDisplayItems;
    }

    // Flattens the tree down to just the leaf log groups whose full name
    // contains the filter text, so someone can search by substring without
    // knowing which category/subcategory a log group landed under -- the
    // checkboxes still bind to the same underlying nodes used for search.
    private static void
    CollectMatchingLeaves(
        IEnumerable<LogGroupNode> nodes,
        string filterText,
        List<LogGroupNode> matches)
    {
        foreach (var node in nodes)
        {
            if (node.IsLeaf)
            {
                if (node.FullPath.Contains(filterText, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(node);
                }

                continue;
            }

            CollectMatchingLeaves(node.Children, filterText, matches);
        }
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "CloudWatch Logs",
                Summary = "Search logs across one or more log groups.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "LOG GROUPS TREE",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Service", Description = "Grouped by AWS service (Lambda, API Gateway...)." },
                            new() { Term = "Domain", Description = "Split further by domain when needed (Contract, Customer...)." },
                            new() { Term = "Else", Description = "Catch-all for anything unmatched." },
                            new() { Term = "core / -a / -b", Description = "Deployment slot suffix in the name, or \"core\" if none." },
                            new() { Term = "Search in all log groups", Description = "Selects every group at once." },
                            new() { Term = "Filter box", Description = "Filters what's shown, not what's selected." },
                            new() { Term = "Collapse all", Description = "Folds every expanded branch back down." }
                        }
                    },
                    new()
                    {
                        Heading = "DEBUG MODE",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Debug mode", Description = "Shows the raw Insights query before running." },
                            new() { Term = "Use Custom Query", Description = "Edit the query directly." }
                        }
                    },
                    new()
                    {
                        Heading = "RESULTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Single file", Description = "One file for everything." },
                            new() { Term = "One file per entry", Description = "One file per log line." }
                        }
                    }
                }
            });
    }

    // Collapses the actual TreeViewItem containers directly, rather than
    // the LogGroupNode.IsExpanded property -- that property was never
    // bound to the containers (no ItemContainerStyle), and adding one
    // turned out to make the tree render blank, so this works off
    // whatever's already been realized instead.
    private void
    CollapseAllLogGroupsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        for (var i = 0; i < LogGroupsTreeView.Items.Count; i++)
        {
            if (LogGroupsTreeView.ItemContainerGenerator.ContainerFromIndex(i) is TreeViewItem item)
            {
                CollapseRecursively(item);
            }
        }
    }

    private static void
    CollapseRecursively(
        TreeViewItem item)
    {
        item.IsExpanded = false;

        for (var i = 0; i < item.Items.Count; i++)
        {
            if (item.ItemContainerGenerator.ContainerFromIndex(i) is TreeViewItem childItem)
            {
                CollapseRecursively(childItem);
            }
        }
    }
}
