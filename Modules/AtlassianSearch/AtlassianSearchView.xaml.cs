using KubaToolKit.Modules.ApiClient;
using KubaToolKit.Modules.AtlassianSearch.Models;
using KubaToolKit.Modules.ProjectInfo;
using KubaToolKit.Shared.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KubaToolKit.Shared.Windows;

namespace KubaToolKit.Modules.AtlassianSearch;

public partial class AtlassianSearchView
    : UserControl
{
    private readonly AtlassianService _atlassianService = new();
    private readonly AtlassianSettingsService _settingsService = new();
    private readonly IncidentLibraryStorageService _incidentStorage = new();
    private AtlassianSettings _settings;

    // Queues are a Jira Service Management concept scoped to one service
    // desk project -- resolved once here so OpenJiraResult can tell whether
    // a given issue's project is a service desk (isServiceDeskIssue).
    private Dictionary<string, string> _jiraServiceDesksByProjectKey = new(StringComparer.OrdinalIgnoreCase);

    private List<IncidentEntry> _incidents = new();
    private IncidentEntry? _selectedIncident;

    private List<IncidentFolder> _folders = new();

    // Which folder paths are expanded in the left panel -- session-only,
    // not persisted: folders are collapsed by default each time the app
    // opens. "" (the synthetic "No folder" header) is a valid member too.
    private readonly HashSet<string> _expandedFolderPaths = new(StringComparer.OrdinalIgnoreCase);

    // Drag state for dragging an incident card onto a folder header (or
    // the "No folder" header) to file it there -- see
    // IncidentCard_PreviewMouseMove/FolderHeader_Drop.
    private Point _dragStartPoint;
    private IncidentListRow? _dragCandidateRow;

    // Set while PopulateFolderCombo is (re)building IncidentFolderCombo's
    // items/selection -- resetting ItemsSource and SelectedValue there
    // fires SelectionChanged on its own, and without this guard that
    // would re-enter IncidentFolderCombo_SelectionChanged and re-save the
    // same folder it just finished populating from.
    private bool _suppressFolderComboEvent;

    // Used by IncidentFolderCombo as the "+ New folder..." row's Value --
    // a NUL byte can't appear in a folder name someone actually typed, so
    // this never collides with one.
    private const string NewFolderSentinel = "\0__new_folder__";

    private string _linkFilterProject = "";
    private string _linkFilterSpace = "";
    private string _linkFilterStatus = "";
    private DateTime? _linkFilterFrom;
    private DateTime? _linkFilterTo;
    private bool _linkShowJira = true;
    private bool _linkShowConfluence = true;

    // null = the links' own storage order; set once either sort arrow is
    // clicked.
    private bool? _linkSortDateAscending;

    private ProjectInfoView? _projectInfoView;

    // Kept in sync with the main nav's own Profile combo (MainWindow shows
    // that combo for Atlassian mode same as everywhere else, see
    // MainWindow.UpdateProfileRowVisibility) rather than keeping a second,
    // separately-selected copy of it in here.
    private string _projectInfoProfile = "";

    public AtlassianSearchView()
    {
        InitializeComponent();

        _settings = _settingsService.Load();

        UpdateStatusForMissingSettings();

        if (_settings.IsComplete)
        {
            _ = LoadJiraLookupsAsync();
        }

        LoadIncidents();
    }

    // Called by MainWindow after a global config import (ConfigExportWindow)
    // reports it wrote something -- that import writes straight to disk
    // (settings file, Incidents folder), bypassing this view's own
    // in-memory copies loaded once back in the constructor. Reloads the
    // same things the constructor loads, minus the live Jira lookups call
    // (those depend on API connectivity, not imported local data).
    public void
    ReloadAfterExternalImport()
    {
        _settings = _settingsService.Load();

        UpdateStatusForMissingSettings();

        LoadIncidents();
    }

    // Called by MainWindow whenever the main nav's Profile combo changes
    // (or, on startup/tab switch, to push its current value) so Project
    // Info always reflects whatever profile is already selected elsewhere
    // in the app, with no separate selection of its own to fall out of
    // sync.
    public void
    SetProjectInfoProfile(
        string? profile)
    {
        _projectInfoProfile = profile ?? "";

        _projectInfoView?.ChangeProfile(_projectInfoProfile);
    }

    private static readonly NameValue AnyOption = new("", "(Any)");

    // LibraryTabRadio has IsChecked="True" in XAML so Issues opens by
    // default -- that fires this Checked handler once during
    // InitializeComponent, before ProjectInfoTabContent -- declared later
    // in the same XAML -- is wired up yet. The null guard skips that
    // first, premature call; the real initial state comes from the
    // panels' own XAML-default Visibility instead (same fix used
    // throughout the app, e.g. API Client's request-config tab strip).
    private void
    AtlassianTab_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (ProjectInfoTabContent == null)
        {
            return;
        }

        // Flush whichever tab is being left, so a debounced save isn't lost
        // to a tab switch happening before its 800ms timer fires.
        _projectInfoView?.FlushPendingSave();

        LibraryTabContent.Visibility =
            LibraryTabRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        ProjectInfoTabContent.Visibility =
            ProjectInfoTabRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (ProjectInfoTabRadio.IsChecked == true && _projectInfoView == null)
        {
            _projectInfoView = new ProjectInfoView(_projectInfoProfile);
            ProjectInfoTabContent.Content = _projectInfoView;
        }
    }

    // ===================================================================
    // Incident library
    // ===================================================================

    private class IncidentListRow
    {
        // True for a folder-header row (just FolderHeaderText shown, no
        // card/click behavior) -- every other field below is only
        // meaningful when this is false.
        public bool IsFolderHeader { get; set; }
        public string FolderHeaderText { get; set; } = "";

        // Full path ("" for the synthetic "No folder" header, which isn't
        // a real IncidentFolder node -- IsNoFolderHeader marks that case
        // so its context menu hides Rename/Delete).
        public string FolderPath { get; set; } = "";
        public bool IsNoFolderHeader { get; set; }
        public bool IsExpanded { get; set; }
        public int Depth { get; set; }

        public IncidentEntry Entry { get; set; } = null!;
        public string Name { get; set; } = "";
        public string CountLabel { get; set; } = "";
        public Brush RowBackground { get; set; } = Brushes.Transparent;
        public Brush RowBorderBrush { get; set; } = Brushes.Transparent;
        public Brush CountForeground { get; set; } = Brushes.Gray;

        // Only set on the selected card, and only when the current search
        // matched somewhere other than the incident's own Name (which is
        // already shown as the card's title) -- a short excerpt around the
        // match, split in three so the middle Run can be styled as a
        // highlight without a converter.
        public Visibility SnippetVisibility { get; set; } = Visibility.Collapsed;
        public string SnippetBefore { get; set; } = "";
        public string SnippetMatch { get; set; } = "";
        public string SnippetAfter { get; set; } = "";
    }

    private class LinkRow
    {
        public IncidentLink Link { get; set; } = null!;
        public bool IsJira { get; set; }
        public bool IsConfluence { get; set; }
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public string Priority { get; set; } = "";
        public string Status { get; set; } = "";
        public string DisplayDate { get; set; } = "";
        public DateTime? SortDate { get; set; }
    }

    private void
    LoadIncidents()
    {
        _incidents = _incidentStorage.LoadIncidents();
        _folders = _incidentStorage.LoadFolders();

        if (MigrateImplicitFolders())
        {
            _incidentStorage.SaveFolders(_folders);
        }

        RefreshIncidentList();
    }

    // Incidents whose Folder was set before the explicit tree existed (or
    // whose folder got deleted/renamed some other way) can reference a
    // path with no matching node -- backfills whatever's missing so every
    // such path still shows up as a real, browsable folder instead of
    // being invisible or only ever inferred.
    private bool
    MigrateImplicitFolders()
    {
        var changed = false;

        foreach (var incident in _incidents)
        {
            if (!string.IsNullOrWhiteSpace(incident.Folder) && EnsureFolderPath(incident.Folder.Trim()))
            {
                changed = true;
            }
        }

        return changed;
    }

    // Walks each "/"-separated segment of fullPath, creating whichever
    // IncidentFolder nodes don't already exist along the way (an
    // already-complete path is a no-op). Returns true if anything was
    // actually added, so callers only persist when something changed.
    private bool
    EnsureFolderPath(
        string fullPath)
    {
        var segments =
            fullPath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (segments.Length == 0)
        {
            return false;
        }

        var changed = false;
        var siblings = _folders;

        foreach (var segment in segments)
        {
            var node = siblings.FirstOrDefault(f => string.Equals(f.Name, segment, StringComparison.OrdinalIgnoreCase));

            if (node == null)
            {
                node = new IncidentFolder { Name = segment };
                siblings.Add(node);
                changed = true;
            }

            siblings = node.Children;
        }

        return changed;
    }

    // Every folder path in the tree, depth-first/alphabetical -- used to
    // populate IncidentFolderCombo (paths only; the tree shape itself
    // only matters to the left panel's own rendering).
    private List<string>
    GetAllFolderPaths()
    {
        var paths = new List<string>();

        void Walk(List<IncidentFolder> nodes, string parentPath)
        {
            foreach (var node in nodes.OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase))
            {
                var path = parentPath.Length == 0 ? node.Name : $"{parentPath}/{node.Name}";

                paths.Add(path);

                Walk(node.Children, path);
            }
        }

        Walk(_folders, "");

        return paths;
    }

    private sealed record FolderLookup(IncidentFolder Node, List<IncidentFolder> ParentChildren, string ParentPath);

    // Resolves a full path to its node, the list it lives in (so a caller
    // can remove/replace it), and its parent's own full path (so a
    // rename/delete can compute the new path for everything under it).
    // Null if fullPath doesn't match an actual node (e.g. stale data).
    private FolderLookup?
    FindFolderNode(
        string fullPath)
    {
        var segments =
            fullPath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (segments.Length == 0)
        {
            return null;
        }

        var parentChildren = _folders;
        var parentPath = "";
        IncidentFolder? node = null;

        foreach (var segment in segments)
        {
            node = parentChildren.FirstOrDefault(f => string.Equals(f.Name, segment, StringComparison.OrdinalIgnoreCase));

            if (node == null)
            {
                return null;
            }

            if (segment != segments[^1])
            {
                parentPath = parentPath.Length == 0 ? node.Name : $"{parentPath}/{node.Name}";
                parentChildren = node.Children;
            }
        }

        return new FolderLookup(node!, parentChildren, parentPath);
    }

    private static bool
    IsUnderFolder(
        string folder,
        string ancestorPath) =>
        string.Equals(folder, ancestorPath, StringComparison.OrdinalIgnoreCase)
        || folder.StartsWith(ancestorPath + "/", StringComparison.OrdinalIgnoreCase);

    private static int
    CountDescendantFolders(
        IncidentFolder node) =>
        node.Children.Count + node.Children.Sum(CountDescendantFolders);

    // Every incident whose Folder is exactly oldPrefix, or starts with
    // "oldPrefix/" (i.e. lives somewhere under it), gets that same prefix
    // replaced with newPrefix -- the only place a folder's full path is
    // actually stored as text; the tree itself only holds each node's own
    // short Name, so a rename/delete never has to touch anything else.
    // newPrefix == "" (promoting something up to the root) un-prefixes
    // it entirely rather than leaving a leading "/".
    private void
    RewriteIncidentFolderPrefix(
        string oldPrefix,
        string newPrefix)
    {
        foreach (var incident in _incidents)
        {
            if (string.Equals(incident.Folder, oldPrefix, StringComparison.OrdinalIgnoreCase))
            {
                incident.Folder = newPrefix;

                _incidentStorage.SaveIncident(incident);
            }
            else if (incident.Folder.StartsWith(oldPrefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = incident.Folder[(oldPrefix.Length + 1)..];

                incident.Folder = newPrefix.Length == 0 ? suffix : $"{newPrefix}/{suffix}";

                _incidentStorage.SaveIncident(incident);
            }
        }
    }

    // Shared by the left panel's "+" button (parentFullPath == "") and a
    // folder's own "New subfolder..." context menu entry.
    private void
    CreateSubfolder(
        string parentFullPath)
    {
        var name =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "New folder",
                "Folder name:");

        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var fullPath = parentFullPath.Length == 0 ? name.Trim() : $"{parentFullPath}/{name.Trim()}";

        if (EnsureFolderPath(fullPath))
        {
            _incidentStorage.SaveFolders(_folders);
        }

        if (parentFullPath.Length > 0)
        {
            _expandedFolderPaths.Add(parentFullPath);
        }

        _expandedFolderPaths.Add(fullPath);

        RefreshIncidentList();
    }

    private void
    RenameFolder(
        string fullPath)
    {
        var lookup = FindFolderNode(fullPath);

        if (lookup == null)
        {
            return;
        }

        var newName =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "Rename folder",
                "Folder name:",
                lookup.Node.Name);

        if (string.IsNullOrWhiteSpace(newName))
        {
            return;
        }

        var newFullPath = lookup.ParentPath.Length == 0 ? newName.Trim() : $"{lookup.ParentPath}/{newName.Trim()}";

        if (string.Equals(newFullPath, fullPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        lookup.Node.Name = newName.Trim();

        RewriteIncidentFolderPrefix(fullPath, newFullPath);

        if (_expandedFolderPaths.Remove(fullPath))
        {
            _expandedFolderPaths.Add(newFullPath);
        }

        _incidentStorage.SaveFolders(_folders);

        if (_selectedIncident != null)
        {
            PopulateFolderCombo();
        }

        RefreshIncidentList();
    }

    // Never deletes an incident -- everything directly or more deeply
    // inside (incidents and subfolders alike) is promoted up to this
    // folder's own parent, then the now-empty node itself is removed.
    private void
    DeleteFolder(
        string fullPath)
    {
        var lookup = FindFolderNode(fullPath);

        if (lookup == null)
        {
            return;
        }

        var incidentCount = _incidents.Count(i => IsUnderFolder(i.Folder, fullPath));
        var subfolderCount = CountDescendantFolders(lookup.Node);

        var message =
            incidentCount == 0 && subfolderCount == 0
                ? $"Delete the empty folder \"{lookup.Node.Name}\"?"
                : $"Delete the folder \"{lookup.Node.Name}\"? {incidentCount} incident(s) and {subfolderCount} "
                    + "subfolder(s) inside will move up to its parent -- nothing is deleted except the folder itself.";

        if (AppMessageBox.Show(message, "Delete folder", MessageBoxButton.YesNo, MessageBoxImage.Warning)
            != MessageBoxResult.Yes)
        {
            return;
        }

        RewriteIncidentFolderPrefix(fullPath, lookup.ParentPath);

        lookup.ParentChildren.Remove(lookup.Node);
        lookup.ParentChildren.AddRange(lookup.Node.Children);

        _expandedFolderPaths.Remove(fullPath);

        _incidentStorage.SaveFolders(_folders);

        if (_selectedIncident != null)
        {
            PopulateFolderCombo();
        }

        RefreshIncidentList();
    }

    private void
    RefreshIncidentList()
    {
        var keywords = ParseSearchKeywords(IncidentSearchBox.Text);
        var searching = keywords.Count > 0;

        var matching =
            _incidents
                .Where(i => !searching || keywords.All(keyword => IncidentMatchesQuery(i, keyword)))
                .ToList();

        var rows = new List<IncidentListRow>();

        void WalkFolder(List<IncidentFolder> nodes, string parentPath, int depth)
        {
            foreach (var node in nodes.OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase))
            {
                var fullPath = parentPath.Length == 0 ? node.Name : $"{parentPath}/{node.Name}";

                var descendantCount = matching.Count(i => IsUnderFolder(i.Folder, fullPath));

                // A folder with nothing matching the current search (and
                // none of its subfolders do either) just isn't shown --
                // same "don't show empty noise" rule this list already
                // followed, extended to the tree.
                if (searching && descendantCount == 0)
                {
                    continue;
                }

                // While actively searching, every folder with a match
                // opens regardless of its remembered collapsed state --
                // otherwise a match sitting inside a folder nobody's
                // expanded would be invisible, indistinguishable from "no
                // match at all".
                var isExpanded = searching || _expandedFolderPaths.Contains(fullPath);

                rows.Add(
                    new IncidentListRow
                    {
                        IsFolderHeader = true,
                        FolderPath = fullPath,
                        FolderHeaderText = $"{node.Name} ({descendantCount})",
                        IsExpanded = isExpanded,
                        Depth = depth
                    });

                if (!isExpanded)
                {
                    continue;
                }

                WalkFolder(node.Children, fullPath, depth + 1);

                var direct =
                    matching
                        .Where(i => string.Equals(i.Folder, fullPath, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase);

                rows.AddRange(direct.Select(i => BuildIncidentRow(i, keywords, depth + 1)));
            }
        }

        WalkFolder(_folders, "", 0);

        var unfiled =
            matching
                .Where(i => string.IsNullOrWhiteSpace(i.Folder))
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

        if (unfiled.Count > 0 || !searching)
        {
            var isExpanded = searching || _expandedFolderPaths.Contains("");

            rows.Add(
                new IncidentListRow
                {
                    IsFolderHeader = true,
                    IsNoFolderHeader = true,
                    FolderPath = "",
                    FolderHeaderText = $"No folder ({unfiled.Count})",
                    IsExpanded = isExpanded,
                    Depth = 0
                });

            if (isExpanded)
            {
                rows.AddRange(unfiled.Select(i => BuildIncidentRow(i, keywords, 1)));
            }
        }

        IncidentListItemsControl.ItemsSource = rows;
    }

    private IncidentListRow
    BuildIncidentRow(
        IncidentEntry i,
        List<string> keywords,
        int depth)
    {
        var isSelected = ReferenceEquals(i, _selectedIncident);

        var snippet =
            isSelected && keywords.Count > 0
                ? BuildIncidentSnippet(i, keywords)
                : null;

        return new IncidentListRow
        {
            Entry = i,
            Depth = depth,
            Name = i.Name,
            CountLabel = i.Links.Count == 1 ? "1 link" : $"{i.Links.Count} links",
            RowBackground = isSelected ? (Brush)FindResource("AccentSoftBrush") : (Brush)FindResource("SurfaceAltBrush"),
            RowBorderBrush = isSelected ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("BorderBrush"),
            CountForeground = isSelected ? (Brush)FindResource("AccentPressedBrush") : (Brush)FindResource("TextMutedBrush"),
            SnippetVisibility = snippet != null ? Visibility.Visible : Visibility.Collapsed,
            SnippetBefore = snippet?.Before ?? "",
            SnippetMatch = snippet?.Match ?? "",
            SnippetAfter = snippet?.After ?? ""
        };
    }

    private void
    FolderHeader_Click(
        object sender,
        MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: IncidentListRow { IsFolderHeader: true } row })
        {
            return;
        }

        if (!_expandedFolderPaths.Remove(row.FolderPath))
        {
            _expandedFolderPaths.Add(row.FolderPath);
        }

        RefreshIncidentList();
    }

    private void
    FolderHeader_Drop(
        object sender,
        DragEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: IncidentListRow { IsFolderHeader: true } row })
        {
            return;
        }

        if (e.Data.GetData(typeof(IncidentEntry)) is not IncidentEntry entry)
        {
            return;
        }

        if (entry.Folder == row.FolderPath)
        {
            return;
        }

        entry.Folder = row.FolderPath;

        _incidentStorage.SaveIncident(entry);

        _expandedFolderPaths.Add(row.FolderPath);

        if (ReferenceEquals(entry, _selectedIncident))
        {
            PopulateFolderCombo();
        }

        RefreshIncidentList();
    }

    private void
    NewRootFolder_Click(
        object sender,
        RoutedEventArgs e) =>
        CreateSubfolder("");

    private void
    NewSubfolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: IncidentListRow row })
        {
            return;
        }

        CreateSubfolder(row.FolderPath);
    }

    private void
    RenameFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: IncidentListRow row })
        {
            return;
        }

        RenameFolder(row.FolderPath);
    }

    private void
    DeleteFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: IncidentListRow row })
        {
            return;
        }

        DeleteFolder(row.FolderPath);
    }

    private void
    IncidentCard_PreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: IncidentListRow row })
        {
            return;
        }

        _dragStartPoint = e.GetPosition(null);
        _dragCandidateRow = row;
    }

    // Drag start is detected here rather than treating every mouse-down
    // as one -- without a movement threshold, the existing "click selects
    // this incident" behavior (IncidentRow_MouseLeftButtonDown, still
    // wired on the very same Border) would be fighting a drag operation
    // on every single click.
    private void
    IncidentCard_PreviewMouseMove(
        object sender,
        MouseEventArgs e)
    {
        if (_dragCandidateRow == null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(null);

        if (Math.Abs(current.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(current.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var row = _dragCandidateRow;
        _dragCandidateRow = null;

        if (sender is DependencyObject element)
        {
            DragDrop.DoDragDrop(element, new DataObject(typeof(IncidentEntry), row.Entry), DragDropEffects.Move);
        }
    }

    // Comma-separated words act as a list of required keywords (AND'd
    // together via IncidentMatchesQuery, one call per keyword) rather than
    // one literal phrase -- "server, 4g, réseau" finds incidents that
    // mention all three, wherever each one happens to appear, not just
    // ones containing that exact comma-joined string.
    private static List<string>
    ParseSearchKeywords(
        string rawQuery) =>
        rawQuery
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    // Beyond the incident's own name, also matches its description/
    // solution text and its linked Jira/Confluence items (key or title) --
    // an incident is often found by a symptom described in the solution,
    // or by the ticket key someone already has in hand, not just its name.
    private static bool
    IncidentMatchesQuery(
        IncidentEntry incident,
        string query) =>
        incident.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || incident.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
        || incident.Solution.Contains(query, StringComparison.OrdinalIgnoreCase)
        || incident.Links.Any(l =>
            l.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || l.Key.Contains(query, StringComparison.OrdinalIgnoreCase));

    private void
    IncidentSearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e) =>
        RefreshIncidentList();

    private void
    NewIncident_Click(
        object sender,
        RoutedEventArgs e)
    {
        var name =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "New incident",
                "Name:");

        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        IncidentEntry entry;

        try
        {
            entry = _incidentStorage.CreateIncident(name);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.Message, "Create error");

            return;
        }

        _incidents.Add(entry);

        SelectIncident(entry);
    }

    private void
    ExportLibraryButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog =
            new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON files (*.json)|*.json",
                FileName = $"Atlassian incidents {DateTime.Now:yyyy-MM-dd}.json"
            };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _incidentStorage.ExportLibrary(dialog.FileName);

            AppMessageBox.Show(
                $"Exported {_incidents.Count} incident(s) to \"{dialog.FileName}\".",
                "Export library");
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianSearchView: failed to export the incident library.", ex);

            AppMessageBox.Show(ex.Message, "Export error");
        }
    }

    private void
    ImportLibraryButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON files (*.json)|*.json" };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var importedCount = _incidentStorage.ImportLibrary(dialog.FileName);

            LoadIncidents();

            AppMessageBox.Show($"Imported {importedCount} incident(s).", "Import library");
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianSearchView: failed to import an incident library file.", ex);

            AppMessageBox.Show(ex.Message, "Import error");
        }
    }

    private void
    ImportFromJiraButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_settings.IsComplete)
        {
            AppMessageBox.Show(
                "Set up the Jira/Confluence connection first (Settings).",
                "Atlassian");

            return;
        }

        var window =
            new ImportFromJiraWindow(
                _atlassianService,
                _settings,
                _incidentStorage,
                onImported: LoadIncidents)
            {
                Owner = Window.GetWindow(this)
            };

        window.ShowDialog();
    }

    private void
    DeleteIncident_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button { Tag: IncidentListRow row })
        {
            return;
        }

        if (AppMessageBox.Show(
                $"Permanently delete the incident \"{row.Entry.Name}\" (including its file)?",
                "Delete incident",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning)
            != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _incidentStorage.DeleteIncidentFile(row.Entry.FilePath ?? "");
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.Message, "Delete error");

            return;
        }

        _incidents.Remove(row.Entry);

        if (ReferenceEquals(_selectedIncident, row.Entry))
        {
            _selectedIncident = null;

            UpdateIncidentDetailPanel();
        }

        RefreshIncidentList();
    }

    private void
    IncidentRow_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: IncidentListRow row })
        {
            return;
        }

        SelectIncident(row.Entry);
    }

    private void
    SelectIncident(
        IncidentEntry entry)
    {
        FlushIncidentDetailEdits();

        _selectedIncident = entry;

        RefreshIncidentList();
        UpdateIncidentDetailPanel();
    }

    // Context window kept small -- this is a one-line preview on the card
    // itself, not a full reading pane.
    private const int SnippetContextChars = 40;

    // Only called for the selected card (see RefreshIncidentList) -- shows
    // where a content search actually matched, right on the card, instead
    // of requiring a trip into the description/solution editor to find it.
    // Name matches aren't snippet-ed: the name is already the card's own
    // title, right above. With several comma-separated keywords, shows
    // wherever the first one of them (in typed order) happens to match --
    // showing all of them at once would crowd the card more than it helps.
    private static (string Before, string Match, string After)?
    BuildIncidentSnippet(
        IncidentEntry entry,
        List<string> keywords)
    {
        foreach (var keyword in keywords)
        {
            var snippet =
                FindSnippet(entry.Description, keyword)
                ?? FindSnippet(entry.Solution, keyword)
                ?? BuildLinkSnippet(entry, keyword);

            if (snippet != null)
            {
                return snippet;
            }
        }

        return null;
    }

    private static (string Before, string Match, string After)?
    BuildLinkSnippet(
        IncidentEntry entry,
        string query)
    {
        var link =
            entry.Links.FirstOrDefault(l =>
                l.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || l.Key.Contains(query, StringComparison.OrdinalIgnoreCase));

        if (link == null)
        {
            return null;
        }

        var text =
            !string.IsNullOrEmpty(link.Key) && !string.IsNullOrEmpty(link.Title)
                ? $"{link.Key} — {link.Title}"
                : (string.IsNullOrEmpty(link.Key) ? link.Title : link.Key);

        return FindSnippet(text, query) ?? ("", text, "");
    }

    private static (string Before, string Match, string After)?
    FindSnippet(
        string text,
        string query)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);

        if (index < 0)
        {
            return null;
        }

        var start = Math.Max(0, index - SnippetContextChars);
        var end = Math.Min(text.Length, index + query.Length + SnippetContextChars);

        var before = (start > 0 ? "…" : "") + text[start..index].TrimStart();
        var match = text.Substring(index, query.Length);
        var after = text[(index + query.Length)..end].TrimEnd() + (end < text.Length ? "…" : "");

        return (before, match, after);
    }

    // Incident rows are plain Borders (not Focusable), so clicking one to
    // switch incidents never fires LostFocus on whichever detail TextBox is
    // currently focused -- without this, an in-progress edit (e.g. the
    // Solution field) is silently overwritten by UpdateIncidentDetailPanel
    // before it ever gets saved.
    private void
    FlushIncidentDetailEdits()
    {
        if (_selectedIncident == null)
        {
            return;
        }

        var name = IncidentNameTextBox.Text.Trim();
        var description = IncidentDescriptionTextBox.Text;
        var solution = IncidentSolutionTextBox.Text;

        var changed = false;

        if (!string.IsNullOrWhiteSpace(name) && name != _selectedIncident.Name)
        {
            _selectedIncident.Name = name;
            changed = true;
        }

        if (description != _selectedIncident.Description)
        {
            _selectedIncident.Description = description;
            changed = true;
        }

        if (solution != _selectedIncident.Solution)
        {
            _selectedIncident.Solution = solution;
            changed = true;
        }

        if (changed)
        {
            SaveSelectedIncident();
        }
    }

    private void
    UpdateIncidentDetailPanel()
    {
        if (_selectedIncident == null)
        {
            NoIncidentSelectedPanel.Visibility = Visibility.Visible;
            IncidentDetailPanel.Visibility = Visibility.Collapsed;

            return;
        }

        NoIncidentSelectedPanel.Visibility = Visibility.Collapsed;
        IncidentDetailPanel.Visibility = Visibility.Visible;

        IncidentNameTextBox.Text = _selectedIncident.Name;
        IncidentDescriptionTextBox.Text = _selectedIncident.Description;
        IncidentSolutionTextBox.Text = _selectedIncident.Solution;

        PopulateFolderCombo();

        LinksSearchBox.Text = "";

        _linkFilterProject = "";
        _linkFilterSpace = "";
        _linkFilterStatus = "";
        _linkFilterFrom = null;
        _linkFilterTo = null;
        _linkSortDateAscending = null;

        PopulateLinkFilterCombos();
        RefreshLinksList();
    }

    private void
    PopulateLinkFilterCombos()
    {
        if (_selectedIncident == null)
        {
            return;
        }

        var projects =
            _selectedIncident.Links
                .Where(l => l.Type == IncidentLinkType.Jira && !string.IsNullOrWhiteSpace(l.Project))
                .Select(l => l.Project)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .Select(s => new NameValue(s, s))
                .Prepend(AnyOption)
                .ToList();

        var spaces =
            _selectedIncident.Links
                .Where(l => l.Type == IncidentLinkType.Confluence && !string.IsNullOrWhiteSpace(l.Space))
                .Select(l => l.Space)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .Select(s => new NameValue(s, s))
                .Prepend(AnyOption)
                .ToList();

        var statuses =
            _selectedIncident.Links
                .Where(l => l.Type == IncidentLinkType.Jira && !string.IsNullOrWhiteSpace(l.Status))
                .Select(l => l.Status)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .Select(s => new NameValue(s, s))
                .Prepend(AnyOption)
                .ToList();

        LinkFilterProjectCombo.ItemsSource = projects;
        LinkFilterProjectCombo.SelectedIndex = 0;

        LinkFilterSpaceCombo.ItemsSource = spaces;
        LinkFilterSpaceCombo.SelectedIndex = 0;

        LinkFilterStatusCombo.ItemsSource = statuses;
        LinkFilterStatusCombo.SelectedIndex = 0;

        LinkFilterFromDatePicker.SelectedDate = null;
        LinkFilterToDatePicker.SelectedDate = null;
    }

    // Every folder currently in use by at least one incident (there's no
    // separate list of folders of their own -- see IncidentEntry.Folder),
    // plus "(No folder)" and a trailing "+ New folder..." action row.
    private void
    PopulateFolderCombo()
    {
        if (_selectedIncident == null)
        {
            return;
        }

        var folders = GetAllFolderPaths().Select(f => new NameValue(f, f));

        var items =
            new List<NameValue> { new("", "(No folder)") }
                .Concat(folders)
                .Append(new NameValue(NewFolderSentinel, "+ New folder..."))
                .ToList();

        _suppressFolderComboEvent = true;

        try
        {
            IncidentFolderCombo.ItemsSource = items;
            IncidentFolderCombo.SelectedValue = _selectedIncident.Folder;
        }
        finally
        {
            _suppressFolderComboEvent = false;
        }
    }

    private void
    IncidentFolderCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_suppressFolderComboEvent || _selectedIncident == null)
        {
            return;
        }

        var value = (string)IncidentFolderCombo.SelectedValue ?? "";

        if (value == NewFolderSentinel)
        {
            var name =
                TextInputWindow.Prompt(
                    Window.GetWindow(this),
                    "New folder",
                    "Folder name:");

            if (string.IsNullOrWhiteSpace(name))
            {
                // Revert the combo away from "+ New folder..." itself,
                // back to whatever this incident's folder actually is.
                PopulateFolderCombo();

                return;
            }

            value = name.Trim();

            if (EnsureFolderPath(value))
            {
                _incidentStorage.SaveFolders(_folders);
            }
        }

        if (value == _selectedIncident.Folder)
        {
            return;
        }

        _selectedIncident.Folder = value;

        if (value.Length > 0)
        {
            _expandedFolderPaths.Add(value);
        }

        SaveSelectedIncident();
        PopulateFolderCombo();
        RefreshIncidentList();
    }

    private void
    IncidentNameTextBox_LostFocus(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedIncident == null)
        {
            return;
        }

        var name = IncidentNameTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name) || name == _selectedIncident.Name)
        {
            return;
        }

        _selectedIncident.Name = name;

        SaveSelectedIncident();
        RefreshIncidentList();
    }

    private void
    IncidentDescriptionTextBox_LostFocus(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedIncident == null)
        {
            return;
        }

        var description = IncidentDescriptionTextBox.Text;

        if (description == _selectedIncident.Description)
        {
            return;
        }

        _selectedIncident.Description = description;

        SaveSelectedIncident();
    }

    private void
    IncidentSolutionTextBox_LostFocus(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedIncident == null)
        {
            return;
        }

        var solution = IncidentSolutionTextBox.Text;

        if (solution == _selectedIncident.Solution)
        {
            return;
        }

        _selectedIncident.Solution = solution;

        SaveSelectedIncident();
    }

    // Wraps the selection (or the whole box, if nothing is selected) in
    // Jira's {code} macro, each tag on its own line -- the only way Jira
    // wiki markup actually renders a multi-line block, e.g. a formatted
    // JSON payload, as monospaced/preformatted instead of collapsing it
    // into one run-on paragraph when pasted into a comment or description.
    private void
    SolutionFormatCode_Click(
        object sender,
        RoutedEventArgs e)
    {
        var textBox = IncidentSolutionTextBox;

        var hasSelection = textBox.SelectionLength > 0;
        var start = hasSelection ? textBox.SelectionStart : 0;
        var length = hasSelection ? textBox.SelectionLength : textBox.Text.Length;

        var selected = textBox.Text.Substring(start, length);

        const string tag = "{code}";

        textBox.Text =
            textBox.Text[..start]
            + tag + "\n" + selected + "\n" + tag
            + textBox.Text[(start + length)..];

        var innerStart = start + tag.Length + 1;

        textBox.Focus();
        textBox.Select(innerStart, selected.Length);

        // LostFocus already fired (clicking this button took focus away
        // from the TextBox) and would have saved the pre-wrap text, so
        // the wrapped result needs its own explicit save here.
        IncidentSolutionTextBox_LostFocus(textBox, new RoutedEventArgs());
    }

    private void
    SaveSelectedIncident()
    {
        if (_selectedIncident == null)
        {
            return;
        }

        try
        {
            _incidentStorage.SaveIncident(_selectedIncident);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.Message, "Save error");
        }
    }

    private void
    RefreshLinksList()
    {
        if (_selectedIncident == null)
        {
            return;
        }

        LinkCountText.Text =
            _selectedIncident.Links.Count == 1
                ? "1 linked item"
                : $"{_selectedIncident.Links.Count} linked items";

        var query = LinksSearchBox.Text.Trim();

        IEnumerable<IncidentLink> links = _selectedIncident.Links;

        links =
            links.Where(l => string.IsNullOrEmpty(query)
                || l.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || l.Key.Contains(query, StringComparison.OrdinalIgnoreCase));

        links =
            links.Where(l =>
                (l.Type == IncidentLinkType.Jira && _linkShowJira)
                || (l.Type == IncidentLinkType.Confluence && _linkShowConfluence));

        if (!string.IsNullOrEmpty(_linkFilterProject))
        {
            links = links.Where(l => string.Equals(l.Project, _linkFilterProject, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(_linkFilterSpace))
        {
            links = links.Where(l => string.Equals(l.Space, _linkFilterSpace, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(_linkFilterStatus))
        {
            links = links.Where(l => string.Equals(l.Status, _linkFilterStatus, StringComparison.OrdinalIgnoreCase));
        }

        if (_linkFilterFrom.HasValue)
        {
            links =
                links.Where(l =>
                    DateTime.TryParse(l.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    && d.Date >= _linkFilterFrom.Value.Date);
        }

        if (_linkFilterTo.HasValue)
        {
            links =
                links.Where(l =>
                    DateTime.TryParse(l.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    && d.Date <= _linkFilterTo.Value.Date);
        }

        var rows =
            links
                .Select(l =>
                {
                    DateTime.TryParse(l.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate);

                    return new LinkRow
                    {
                        Link = l,
                        IsJira = l.Type == IncidentLinkType.Jira,
                        IsConfluence = l.Type == IncidentLinkType.Confluence,
                        Key = l.Key,
                        Title = l.Title,
                        Subtitle = l.Type == IncidentLinkType.Jira ? "Jira ticket" : $"Confluence page · {l.Space}",
                        Priority = l.Priority,
                        Status = l.Status,
                        SortDate = parsedDate == default ? null : parsedDate,
                        DisplayDate = parsedDate == default ? "" : parsedDate.ToString("yyyy-MM-dd")
                    };
                })
                .ToList();

        if (_linkSortDateAscending.HasValue)
        {
            rows =
                (_linkSortDateAscending.Value
                    ? rows.OrderBy(r => r.SortDate ?? DateTime.MinValue)
                    : rows.OrderByDescending(r => r.SortDate ?? DateTime.MinValue))
                    .ToList();
        }

        LinksItemsControl.ItemsSource = rows;

        var isFiltered =
            !string.IsNullOrEmpty(query)
            || !string.IsNullOrEmpty(_linkFilterSpace)
            || !string.IsNullOrEmpty(_linkFilterStatus)
            || _linkFilterFrom.HasValue
            || _linkFilterTo.HasValue;

        if (_selectedIncident.Links.Count == 0)
        {
            NoLinksText.Text = "No ticket or page linked yet. Click \"Link an item\" to search for one.";
            NoLinksText.Visibility = Visibility.Visible;
        }
        else if (rows.Count == 0)
        {
            NoLinksText.Text = isFiltered ? "No link matches the current search/filters." : "";
            NoLinksText.Visibility = Visibility.Visible;
        }
        else
        {
            NoLinksText.Visibility = Visibility.Collapsed;
        }
    }

    private void
    LinkFilterProjectCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        _linkFilterProject = (string)LinkFilterProjectCombo.SelectedValue;

        RefreshLinksList();
    }

    private void
    LinkFilterSpaceCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        _linkFilterSpace = (string)LinkFilterSpaceCombo.SelectedValue;

        RefreshLinksList();
    }

    private void
    LinkTypeFilterCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        // Both checkboxes default to IsChecked="True" in XAML, which fires
        // Checked during InitializeComponent itself -- for the first one
        // parsed, that's before the second one's x:Name field, or anything
        // declared later in the same XAML (LinksItemsControl included, via
        // RefreshLinksList below), is assigned yet.
        if (LinkShowJiraCheckBox == null || LinkShowConfluenceCheckBox == null || LinksItemsControl == null)
        {
            return;
        }

        _linkShowJira = LinkShowJiraCheckBox.IsChecked == true;
        _linkShowConfluence = LinkShowConfluenceCheckBox.IsChecked == true;

        RefreshLinksList();
    }

    private void
    LinkFilterStatusCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        _linkFilterStatus = (string)LinkFilterStatusCombo.SelectedValue;

        RefreshLinksList();
    }

    private void
    LinkFilterDatePicker_SelectedDateChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        _linkFilterFrom = LinkFilterFromDatePicker.SelectedDate;
        _linkFilterTo = LinkFilterToDatePicker.SelectedDate;

        RefreshLinksList();
    }

    private void
    LinkSortDateAscendingButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        _linkSortDateAscending = true;

        RefreshLinksList();
    }

    private void
    LinkSortDateDescendingButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        _linkSortDateAscending = false;

        RefreshLinksList();
    }

    private void
    LinksSearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e) =>
        RefreshLinksList();

    private void
    AttachLink_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedIncident == null)
        {
            return;
        }

        if (!_settings.IsComplete)
        {
            AppMessageBox.Show(
                "Set up the Jira/Confluence connection first (Settings).",
                "Atlassian");

            return;
        }

        var window =
            new AttachLinkWindow(
                _atlassianService,
                _settings,
                _incidentStorage,
                _selectedIncident,
                onLinksChanged: () =>
                {
                    // A newly-attached item's project/space/status won't be
                    // in the filter dropdowns until they're rebuilt from
                    // the incident's current links -- otherwise it stays
                    // invisible to those filters until the incident is
                    // reselected.
                    PopulateLinkFilterCombos();
                    RefreshLinksList();
                    RefreshIncidentList();
                })
            {
                Owner = Window.GetWindow(this)
            };

        window.ShowDialog();
    }

    private void
    Unlink_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LinkRow row } || _selectedIncident == null)
        {
            return;
        }

        if (AppMessageBox.Show(
                $"Unlink \"{row.Title}\" from this incident?",
                "Unlink item",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning)
            != MessageBoxResult.Yes)
        {
            return;
        }

        _selectedIncident.Links.Remove(row.Link);

        SaveSelectedIncident();
        PopulateLinkFilterCombos();
        RefreshLinksList();
        RefreshIncidentList();
    }

    private void
    LinkRow_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || sender is not FrameworkElement { Tag: LinkRow row })
        {
            return;
        }

        if (row.Link.Type == IncidentLinkType.Jira)
        {
            OpenJiraResult(
                new JiraSearchResult
                {
                    Key = row.Link.Key,
                    Project = row.Link.Project,
                    Summary = row.Link.Title,
                    Priority = row.Link.Priority,
                    Status = row.Link.Status,
                    Url = row.Link.Url
                });
        }
        else
        {
            OpenConfluenceResult(
                new ConfluenceSearchResult
                {
                    Id = row.Link.PageId,
                    Title = row.Link.Title,
                    Space = row.Link.Space,
                    Url = row.Link.Url
                });
        }
    }

    // ===================================================================
    // Shared: settings, popout, opening a result
    // ===================================================================

    // The two Jira lookups the Library's link badges/detail viewer still
    // need on their own -- status category drives each status badge's
    // color (JiraStatusColors), service desk membership decides whether
    // OpenJiraResult opens an issue as a service-desk ticket.
    private async Task
    LoadJiraLookupsAsync()
    {
        var statusCategoriesTask = _atlassianService.GetJiraStatusCategories(_settings);
        var serviceDesksTask = _atlassianService.GetJiraServiceDesksByProjectKey(_settings);

        await Task.WhenAll(statusCategoriesTask, serviceDesksTask);

        JiraStatusColors.CategoryByStatus = statusCategoriesTask.Result;
        _jiraServiceDesksByProjectKey = serviceDesksTask.Result;
    }

    private void
    UpdateStatusForMissingSettings()
    {
        if (!_settings.IsComplete)
        {
            StatusText.Text = "Set up the Jira/Confluence connection first (Settings).";
            StatusText.Visibility = Visibility.Visible;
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
                ModuleName = "Atlassian",
                Summary = "Issues (an incident library) plus Project Info in the other tab.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "INCIDENTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Description", Description = "Short summary, shown under the name." },
                            new() { Term = "Solution", Description = "What actually fixed it." },
                            new() { Term = "{ }", Description = "Wraps the selection in Jira's code block macro." },
                            new() { Term = "Link an item", Description = "Attaches a Jira ticket or Confluence page by searching Atlassian." },
                            new() { Term = "Import from Jira", Description = "Bulk-creates incidents from a Jira search (resolved tickets by default)." }
                        }
                    },
                    new()
                    {
                        Heading = "LINKS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Search box", Description = "Filters the linked tickets/pages by keyword." },
                            new() { Term = "Project / Space / Status", Description = "Filter linked items further; dates filter by last update." }
                        }
                    },
                    new()
                    {
                        Heading = "OTHER TAB",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Project Info", Description = "Contacts, network info and files per project." }
                        }
                    }
                }
            });
    }

    private void
    SettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var result =
            AtlassianSettingsWindow.Prompt(Window.GetWindow(this), _settings);

        if (result == null)
        {
            return;
        }

        _settings = result;
        _settingsService.Save(_settings);

        StatusText.Text = "";
        StatusText.Visibility = Visibility.Collapsed;

        _ = LoadJiraLookupsAsync();
    }

    private static void
    OpenUrl(
        string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianSearchView: failed to open '{url}'.", ex);

            AppMessageBox.Show(ex.ToString(), "Atlassian");
        }
    }

    // Falls back to the browser if a result somehow has no content Id
    // (shouldn't happen for a real search hit, but the parsing here is
    // defensive throughout, so this stays defensive too).
    private void
    OpenConfluenceResult(
        ConfluenceSearchResult result)
    {
        if (string.IsNullOrWhiteSpace(result.Id))
        {
            OpenUrl(result.Url);

            return;
        }

        // No Owner: an owned non-modal window minimizing/restoring can
        // cascade to the main window in WPF -- same reasoning as the
        // other popups (MainWindow_Closing closes it explicitly instead).
        var window = new ConfluencePageViewerWindow(_atlassianService, _settings, result.Id, result.Title, result.Url);

        WindowActivation.ShowActivated(window);
    }

    private void
    OpenJiraResult_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is Button { DataContext: JiraSearchResult result })
        {
            OpenJiraResult(result);
        }
    }

    private void
    OpenJiraResult(
        JiraSearchResult result)
    {
        if (string.IsNullOrWhiteSpace(result.Key))
        {
            OpenUrl(result.Url);

            return;
        }

        var isServiceDeskIssue = _jiraServiceDesksByProjectKey.ContainsKey(result.Project);

        // No Owner: an owned non-modal window minimizing/restoring can
        // cascade to the main window in WPF -- same reasoning as the
        // other popups (MainWindow_Closing closes it explicitly instead).
        var window =
            new JiraIssueViewerWindow(_atlassianService, _settings, result.Key, result.Url, isServiceDeskIssue);

        WindowActivation.ShowActivated(window);
    }
}
