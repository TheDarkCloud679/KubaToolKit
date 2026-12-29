using KubaToolKit.Modules.AtlassianSearch.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace KubaToolKit.Modules.AtlassianSearch;

// Bulk-creates IncidentEntry rows straight from a Jira search, rather than
// the Library's usual one-by-one "+ New" then "Link an item" flow -- meant
// for seeding the library from tickets that already exist and are already
// resolved, not for day-to-day single-incident write-ups.
//
// Deliberately scoped and conservative: the search never runs unfiltered
// (see AtlassianService.SearchJiraForIncidentImport), a ticket already
// linked anywhere in the library can't be re-imported as a duplicate, and
// the new entry's Solution field is always left blank -- Jira has no
// field that reliably maps to "what actually fixed it", so nothing is
// guessed there; a human still has to write that part.
public partial class ImportFromJiraWindow
    : Window
{
    private readonly AtlassianService _atlassianService;
    private readonly AtlassianSettings _settings;
    private readonly IncidentLibraryStorageService _storage;
    private readonly Action _onImported;

    private static readonly NameValue AnyOption = new("", "(Any)");

    // Backs the "Exclude reporter(s)" popup's checklist -- kept as one
    // list of the same objects throughout, so typing in the filter box
    // only changes which of them ReporterChecklistItemsControl shows, it
    // never loses a checkbox's state by rebuilding the underlying rows.
    // Seeded from GetJiraUsers (real people, available before the first
    // search) and then grown by MergeReportersFromResults after every
    // search with whichever reporters actually show up there -- that's
    // the only way an automation/bot account (e.g. "Pandora") ends up on
    // the list at all: GetJiraUsers only returns accountType "atlassian"
    // (human) accounts, so a bot that has genuinely reported tickets
    // would otherwise never be offered as something to exclude.
    private List<SelectableReporter> _reporters = new();

    public ImportFromJiraWindow(
        AtlassianService atlassianService,
        AtlassianSettings settings,
        IncidentLibraryStorageService storage,
        Action onImported)
    {
        InitializeComponent();

        _atlassianService = atlassianService;
        _settings = settings;
        _storage = storage;
        _onImported = onImported;

        _ = LoadFilterOptionsAsync();
    }

    private async Task
    LoadFilterOptionsAsync()
    {
        try
        {
            var projectsTask = _atlassianService.GetJiraProjects(_settings);
            var statusesTask = _atlassianService.GetJiraStatuses(_settings);
            var issueTypesTask = _atlassianService.GetJiraIssueTypes(_settings);

            await Task.WhenAll(projectsTask, statusesTask, issueTypesTask);

            FilterProjectCombo.ItemsSource = new List<NameValue> { AnyOption }.Concat(projectsTask.Result).ToList();
            FilterProjectCombo.SelectedIndex = 0;

            FilterStatusCombo.ItemsSource = new List<NameValue> { AnyOption }.Concat(statusesTask.Result).ToList();
            FilterStatusCombo.SelectedIndex = 0;

            FilterIssueTypeCombo.ItemsSource = new List<NameValue> { AnyOption }.Concat(issueTypesTask.Result).ToList();
            FilterIssueTypeCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            Logger.Error("ImportFromJiraWindow: failed to load filter options.", ex);
        }

        // Kept on its own task, not awaited alongside Project/Status above
        // -- GetJiraUsers now pages through every user on the site (see
        // its own comment), which can take several round trips on a site
        // with many accounts. Project/Status only ever need one call each
        // and have no reason to sit blocked behind that.
        _ = LoadReportersAsync();
    }

    private async Task
    LoadReportersAsync()
    {
        try
        {
            var users = await _atlassianService.GetJiraUsers(_settings);

            _reporters =
                users
                    .Select(u => new SelectableReporter { Name = u.Display })
                    .ToList();

            RefreshReporterChecklist();
        }
        catch (Exception ex)
        {
            Logger.Error("ImportFromJiraWindow: failed to load the reporter checklist.", ex);
        }
    }

    private void
    ExcludeReporterButton_Click(
        object sender,
        RoutedEventArgs e) =>
        ExcludeReporterPopup.IsOpen = !ExcludeReporterPopup.IsOpen;

    private void
    ReporterFilterTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e) =>
        RefreshReporterChecklist();

    private void
    RefreshReporterChecklist()
    {
        var filter = ReporterFilterTextBox.Text.Trim();

        var shown =
            string.IsNullOrEmpty(filter)
                ? _reporters
                : _reporters.Where(r => r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        ReporterChecklistItemsControl.ItemsSource =
            shown.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();

        NoReportersText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void
    ReporterCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        var excludedCount = _reporters.Count(r => r.IsExcluded);

        ExcludeReporterButton.Content =
            excludedCount == 0 ? "Exclude reporter(s)" : $"Exclude reporter(s) ({excludedCount})";
    }

    // Adds whichever reporters this particular search actually turned up
    // and that GetJiraUsers didn't already seed the list with -- existing
    // SelectableReporter objects (and whatever they're checked to) are
    // left untouched, only genuinely new names are appended, so this is
    // safe to call after every search without losing a prior exclusion.
    private void
    MergeReportersFromResults(
        List<JiraSearchResult> results)
    {
        var existingNames = new HashSet<string>(_reporters.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);

        var added = false;

        foreach (var name in results.Select(r => r.Reporter).Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            if (existingNames.Add(name))
            {
                _reporters.Add(new SelectableReporter { Name = name });

                added = true;
            }
        }

        if (added)
        {
            RefreshReporterChecklist();
        }
    }

    private async void
    SearchButton_Click(
        object sender,
        RoutedEventArgs e) =>
        await RunSearchAsync();

    private async Task
    RunSearchAsync()
    {
        var projectValue = (string)FilterProjectCombo.SelectedValue ?? "";
        var statusValue = (string)FilterStatusCombo.SelectedValue ?? "";
        var issueTypeValue = (string)FilterIssueTypeCombo.SelectedValue ?? "";
        var resolvedOnly = ResolvedOnlyCheckBox.IsChecked == true;
        var excludedReporters = _reporters.Where(r => r.IsExcluded).Select(r => r.Name).ToList();
        var extraJql = ExtraJqlTextBox.Text.Trim();

        if (string.IsNullOrEmpty(projectValue)
            && string.IsNullOrEmpty(statusValue)
            && string.IsNullOrEmpty(issueTypeValue)
            && !resolvedOnly
            && excludedReporters.Count == 0
            && string.IsNullOrEmpty(extraJql))
        {
            AppMessageBox.Show(
                "Set at least one filter (project, status, type, \"Resolved only\", excluded reporter(s), or extra JQL) before searching -- this never runs against every issue on the site.",
                "Import from Jira");

            return;
        }

        SearchProgressBar.Visibility = Visibility.Visible;
        SearchButton.IsEnabled = false;
        EmptyStateText.Visibility = Visibility.Collapsed;
        StatusText.Text = "Searching...";

        try
        {
            var projectFilter =
                string.IsNullOrEmpty(projectValue) ? JiraFieldFilter.Empty : new JiraFieldFilter(projectValue, "=");

            var statusFilter =
                string.IsNullOrEmpty(statusValue) ? JiraFieldFilter.Empty : new JiraFieldFilter(statusValue, "=");

            var issueTypeFilter =
                string.IsNullOrEmpty(issueTypeValue) ? JiraFieldFilter.Empty : new JiraFieldFilter(issueTypeValue, "=");

            var resultsTask =
                _atlassianService.SearchJiraForIncidentImport(
                    _settings,
                    projectFilter,
                    statusFilter,
                    issueTypeFilter,
                    resolvedOnly,
                    excludedReporters,
                    extraJql);

            // Loaded fresh each search (rather than once in the
            // constructor) so an import that already happened earlier in
            // this same window session is reflected in the next search's
            // "Already in library" badges too.
            var existingKeys =
                new HashSet<string>(
                    _storage.LoadIncidents()
                        .SelectMany(i => i.Links)
                        .Where(l => l.Type == IncidentLinkType.Jira && !string.IsNullOrWhiteSpace(l.Key))
                        .Select(l => l.Key),
                    StringComparer.OrdinalIgnoreCase);

            var results = await resultsTask;

            MergeReportersFromResults(results);

            var rows =
                results
                    .Select(r =>
                    {
                        DateTime.TryParse(r.UpdatedDisplay, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed);

                        var alreadyInLibrary = existingKeys.Contains(r.Key);

                        return new JiraImportRow
                        {
                            Result = r,
                            AlreadyInLibrary = alreadyInLibrary,
                            IsSelected = !alreadyInLibrary,
                            DisplayDate = parsed == default ? "" : parsed.ToString("yyyy-MM-dd")
                        };
                    })
                    .ToList();

            ResultsItemsControl.ItemsSource = rows;

            var alreadyCount = rows.Count(r => r.AlreadyInLibrary);

            StatusText.Text =
                rows.Count == 0
                    ? "No matching ticket found."
                    : alreadyCount == 0
                        ? $"{rows.Count} ticket(s) found."
                        : $"{rows.Count} ticket(s) found, {alreadyCount} already in the library.";

            EmptyStateText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Logger.Error("ImportFromJiraWindow: search failed.", ex);

            StatusText.Text = "";

            AppMessageBox.Show(ex.Message, "Search error");
        }
        finally
        {
            SearchProgressBar.Visibility = Visibility.Collapsed;
            SearchButton.IsEnabled = true;
        }
    }

    private void
    SelectAllButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        foreach (var row in CurrentRows().Where(r => !r.AlreadyInLibrary))
        {
            row.IsSelected = true;
        }
    }

    private void
    SelectNoneButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        foreach (var row in CurrentRows())
        {
            row.IsSelected = false;
        }
    }

    private List<JiraImportRow>
    CurrentRows() =>
        ResultsItemsControl.ItemsSource as List<JiraImportRow> ?? new List<JiraImportRow>();

    private async void
    ImportButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var selected =
            CurrentRows().Where(r => r.IsSelected && !r.AlreadyInLibrary).ToList();

        if (selected.Count == 0)
        {
            AppMessageBox.Show("Select at least one ticket to import first.", "Import from Jira");

            return;
        }

        ImportButton.IsEnabled = false;
        SearchButton.IsEnabled = false;
        SearchProgressBar.Visibility = Visibility.Visible;

        var imported = 0;
        var failed = new List<string>();

        try
        {
            // Bounded concurrency for the description fetches -- same
            // reasoning as AtlassianService.InlineImages: no documented
            // Atlassian rate limit to check against for plain authenticated
            // GETs, but bursting one request per selected ticket at once
            // isn't worth it either.
            const int maxConcurrentFetches = 5;

            using var throttle = new SemaphoreSlim(maxConcurrentFetches);

            var fetchTasks =
                selected
                    .Select(async row =>
                    {
                        await throttle.WaitAsync();

                        try
                        {
                            var description =
                                await _atlassianService.GetJiraIssuePlainDescription(_settings, row.Result.Key);

                            return (row, description);
                        }
                        finally
                        {
                            throttle.Release();
                        }
                    })
                    .ToList();

            var fetched = await Task.WhenAll(fetchTasks);

            foreach (var (row, description) in fetched)
            {
                try
                {
                    var entry = _storage.CreateIncident(row.Result.Summary);

                    entry.Description = description;

                    entry.Links.Add(
                        new IncidentLink
                        {
                            Type = IncidentLinkType.Jira,
                            Key = row.Result.Key,
                            Project = row.Result.Project,
                            Priority = row.Result.Priority,
                            Status = row.Result.Status,
                            Title = row.Result.Summary,
                            Url = row.Result.Url,
                            Date = row.Result.UpdatedDisplay
                        });

                    _storage.SaveIncident(entry);

                    row.AlreadyInLibrary = true;
                    row.IsSelected = false;

                    imported++;
                }
                catch (Exception ex)
                {
                    Logger.Error($"ImportFromJiraWindow: failed to create an incident for '{row.Result.Key}'.", ex);

                    failed.Add(row.Result.Key);
                }
            }
        }
        finally
        {
            SearchProgressBar.Visibility = Visibility.Collapsed;
            SearchButton.IsEnabled = true;
            ImportButton.IsEnabled = true;
        }

        // Repaints the "Already in library" badges on the rows just
        // imported without a fresh search -- ItemsSource already holds
        // the mutated row objects, DataGrid just needs telling to re-draw.
        ResultsItemsControl.Items.Refresh();

        if (imported > 0)
        {
            _onImported();
        }

        var message = $"{imported} incident(s) created.";

        if (failed.Count > 0)
        {
            message += $"\n\nFailed for: {string.Join(", ", failed)}.";
        }

        AppMessageBox.Show(message, "Import from Jira");
    }

    private void
    CloseButton_Click(
        object sender,
        RoutedEventArgs e) =>
        Close();
}
