using KubaToolKit.Modules.CloudTrail.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace KubaToolKit.Modules.CloudTrail;

public partial class CloudTrailView
    : UserControl
{
    private readonly CloudTrailService _cloudTrailService = new();
    private CancellationTokenSource? _searchCancellation;

    public CloudTrailView()
    {
        InitializeComponent();
    }

    public bool IsSearchRunning => _searchCancellation != null;

    public void
    CancelSearch()
    {
        _searchCancellation?.Cancel();
    }

    public async Task
    RunSearchAsync(
        string profile,
        string attributeKey,
        string attributeValue,
        DateTime? startDate,
        string startTime,
        DateTime? endDate,
        string endTime)
    {
        Logger.Debug(
            $"CloudTrailView: search attribute='{attributeKey}' value='{attributeValue}' (profile '{profile}').");

        try
        {
            EventsGroupedItemsControl.ItemsSource = null;
            SearchProgressBar.Value = 0;
            SearchProgressBar.IsIndeterminate = true;
            ProgressTextBlock.Text = "Searching CloudTrail...";

            var progress =
                new Progress<int>(count =>
                {
                    ProgressTextBlock.Text = $"Searching... {count} event(s) found so far";
                });

            _searchCancellation = new CancellationTokenSource();

            var (results, truncated) =
                await _cloudTrailService.SearchEvents(
                    profile,
                    attributeKey,
                    attributeValue,
                    startDate,
                    startTime,
                    endDate,
                    endTime,
                    progress,
                    _searchCancellation.Token);

            Logger.Info(
                $"CloudTrailView: search completed, {results.Count} result(s)"
                + (truncated ? " (truncated)." : "."));

            DisplayResults(results, truncated);
        }
        catch (OperationCanceledException)
        {
            Logger.Debug("CloudTrailView: search cancelled.");

            ProgressTextBlock.Text = "Search cancelled";
        }
        catch (Exception ex)
        {
            if (AwsSsoService.IsSsoExpired(ex))
            {
                Logger.Debug("CloudTrailView: SSO session expired, attempting reconnection.");

                var success = await AwsSsoService.Login();

                if (success)
                {
                    await RunSearchAsync(
                        profile,
                        attributeKey,
                        attributeValue,
                        startDate,
                        startTime,
                        endDate,
                        endTime);

                    return;
                }
            }

            Logger.Error("CloudTrailView: search failed.", ex);

            AppMessageBox.Show(ex.ToString(), "Search error");
        }
        finally
        {
            SearchProgressBar.IsIndeterminate = false;
            _searchCancellation = null;
        }
    }

    private void
    EventsDataGrid_DoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        try
        {
            if (sender is not DataGrid dataGrid)
            {
                return;
            }

            if (dataGrid.SelectedItem is not CloudTrailEventItem selectedEvent)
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
                    var viewer = new JsonViewerWindow(selectedEvent.CloudTrailEventJson);
                    viewer.Show();
                }));
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.ToString(), "Viewer error");
        }
    }

    private void
    DisplayResults(
        List<CloudTrailEventItem> results,
        bool truncated)
    {
        var groupedResults =
            results
                .GroupBy(x => x.EventSource)
                .OrderBy(x => x.Key)
                .Select(g =>
                    new CloudTrailEventGroup
                    {
                        EventSource = g.Key,
                        Count = g.Count(),

                        Events =
                            new ObservableCollection<CloudTrailEventItem>(
                                g.OrderByDescending(x => x.Timestamp))
                    })
                .ToList();

        EventsGroupedItemsControl.ItemsSource = groupedResults;

        SearchProgressBar.Value = 0;

        ProgressTextBlock.Text =
            $"Done ({results.Count} results)";
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "CloudTrail",
                Summary = "Search CloudTrail events for the selected profile.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "SEARCH",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Attribute", Description = "Which field the search text matches (event name, user, resource...)." },
                            new() { Term = "All events", Description = "Attribute left blank -- no filter beyond the date range." }
                        }
                    },
                    new()
                    {
                        Heading = "RESULTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Event source", Description = "Groups results by the AWS service that logged the event." },
                            new() { Term = "Double-click a row", Description = "Opens the event's full raw JSON." }
                        }
                    }
                }
            });
    }
}
