using KubaToolKit.Modules.S3Explorer.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace KubaToolKit.Modules.S3Explorer;

public partial class S3ExplorerView
    : UserControl
{
    private readonly S3Service _s3Service = new();
    private readonly ObservableCollection<S3ObjectItem> _s3Files = new();
    private readonly ObservableCollection<S3Node> _s3Tree = new();
    private string? _currentProfile;
    private string? _s3SearchPrefix;
    private string? _currentS3Prefix;
    private bool _isOpeningS3File;
    private ArchiveExplorerWindow? _archiveExplorer;
    private CancellationTokenSource? _downloadCancellation;

    private const int ContentSearchMaxCandidates = 2000;

    // LoadFirstFilesPage pages through every ListObjectsV2 page itself
    // (1000 keys each) rather than stopping after the first and waiting
    // for a "Load more" click -- set while that loop is running so
    // CancelLoadS3Files_Click has something to cancel on a folder with
    // enough files that this takes a while.
    private CancellationTokenSource? _s3LoadFilesCancellation;

    public S3ExplorerView()
    {
        InitializeComponent();

        UpdateSelectionState();
    }

    public async Task
    OnProfileChanged(
        string? profile)
    {
        // MainWindow calls this every time the S3 module becomes the
        // active one, not just when the profile actually changed --
        // reloading the bucket list from scratch every time reset the
        // selected bucket (and whatever folder was open in it) back to
        // square one on every switch away and back, for no reason.
        if (profile == _currentProfile && BucketCombo.ItemsSource != null)
        {
            return;
        }

        _currentProfile =
            profile;

        await LoadBuckets();
    }

    private async Task
    LoadBuckets()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_currentProfile))
            {
                return;
            }

            BucketCombo.IsEnabled = false;
            BucketCombo.ItemsSource = null;

            var buckets =
                await _s3Service.GetBuckets(_currentProfile);

            Logger.Info(
                $"S3ExplorerView: {buckets.Count} bucket(s) loaded (profile '{_currentProfile}').");

            BucketCombo.ItemsSource = buckets;

            if (buckets.Any())
            {
                BucketCombo.SelectedIndex = 0;
            }
        }
        catch (Exception ex)
        {
            if (AwsSsoService.IsSsoExpired(ex))
            {
                Logger.Debug("S3ExplorerView: SSO session expired, attempting reconnection.");

                var success =
                    await AwsSsoService.Login();

                if (success)
                {
                    await LoadBuckets();
                    return;
                }
            }

            Logger.Error(
                $"S3ExplorerView: failed to load buckets (profile '{_currentProfile}').",
                ex);

            AppMessageBox.Show(
                ex.ToString(),
                "S3 loading error");
        }
        finally
        {
            BucketCombo.IsEnabled = true;
        }
    }

    private async void
BucketCombo_SelectionChanged(
    object sender,
    SelectionChangedEventArgs e)
    {
        await LoadS3RootFolders();
    }

    private async Task
LoadS3RootFolders()

    {
        try
        {
            var bucket =
                BucketCombo
                    .SelectedItem?
                    .ToString();

            if (string.IsNullOrWhiteSpace(
                    _currentProfile)
                ||
                string.IsNullOrWhiteSpace(
                    bucket))
            {
                return;
            }

            S3TreeView.ItemsSource =
                null;

            _s3Tree.Clear();

            BreadcrumbItemsControl.Items.Clear();

            SearchScopeChip.Visibility =
                Visibility.Collapsed;

            _s3SearchPrefix =
                null;

            _s3Files.Clear();

            UpdateSelectionState();

            var folders =
                await _s3Service
                    .GetFolders(
                        _currentProfile,
                        bucket);

            foreach (var folder
                     in folders)
            {
                var node =
    new S3Node
    {
        Name =
            folder
                .TrimEnd('/')
                .Split('/')
                .Last(),

        Prefix =
            folder
    };

                node.Children.Add(
                    new S3Node
                    {
                        Name = "Loading..."
                    });
                _s3Tree.Add(
                    node);
            }

            S3TreeView.ItemsSource =
                _s3Tree;
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "S3 folders error");
        }
    }

    private async Task
LoadS3Children(
    S3Node node)
    {
        try
        {
            if (node.IsLoaded)
            {
                return;
            }

            var bucket =
                BucketCombo
                    .SelectedItem?
                    .ToString();

            if (string.IsNullOrWhiteSpace(
                    _currentProfile)
                ||
                string.IsNullOrWhiteSpace(
                    bucket))
            {
                return;
            }

            var folders =
                await _s3Service
                    .GetFolders(
                        _currentProfile,
                        bucket,
                        node.Prefix);

            node.Children.Clear();

            foreach (var folder
                     in folders)
            {
                var child =
                    new S3Node
                    {
                        Name =
                            folder
                                .TrimEnd('/')
                                .Split('/')
                                .Last(),

                        Prefix =
                            folder
                    };

                child.Children.Add(
                    new S3Node
                    {
                        Name =
                            "Loading..."
                    });

                node.Children.Add(
                    child);
            }

            node.IsLoaded =
                true;
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "S3 expand error");
        }
    }

    private async void
    S3TreeViewItem_Expanded(
        object sender,
        RoutedEventArgs e)
    {
        if (e.OriginalSource
            is not TreeViewItem item)
        {
            return;
        }

        if (item.DataContext
            is not S3Node node)
        {
            return;
        }

        await LoadS3Children(
            node);
    }

    private async void
S3TreeView_SelectedItemChanged(
    object sender,
    RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue
            is not S3Node node)
        {
            return;
        }

        await NavigateToPrefix(
            node.Prefix);
    }

    // The breadcrumb is a display + shortcut, not a synced view of the
    // tree: clicking a crumb reloads the file list for that prefix
    // directly instead of trying to locate/expand/select the matching
    // TreeViewItem, which WPF doesn't expose a simple API for.
    private void
    UpdateBreadcrumb(
        string prefix)
    {
        BreadcrumbItemsControl.Items.Clear();

        var root =
            new TextBlock
            {
                Text = "bucket",
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextSecondaryBrush")
            };

        root.MouseLeftButtonUp +=
            (_, _) => _ = NavigateToPrefix("");

        BreadcrumbItemsControl.Items.Add(
            root);

        var segments =
            prefix
                .Split('/', StringSplitOptions.RemoveEmptyEntries);

        var accumulated =
            "";

        for (var i = 0; i < segments.Length; i++)
        {
            accumulated +=
                segments[i] + "/";

            var isLast =
                i == segments.Length - 1;

            var segmentPrefix =
                accumulated;

            BreadcrumbItemsControl.Items.Add(
                new TextBlock
                {
                    Text = "/",
                    Margin = new Thickness(6, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)FindResource("TextMutedBrush")
                });

            var segmentBlock =
                new TextBlock
                {
                    Text = segments[i],
                    Cursor = isLast ? Cursors.Arrow : Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = isLast ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = (Brush)FindResource(isLast ? "TextPrimaryBrush" : "TextSecondaryBrush")
                };

            if (!isLast)
            {
                segmentBlock.MouseLeftButtonUp +=
                    (_, _) => _ = NavigateToPrefix(segmentPrefix);
            }

            BreadcrumbItemsControl.Items.Add(
                segmentBlock);
        }
    }

    private async Task
    NavigateToPrefix(
        string prefix)
    {
        try
        {
            var bucket =
                BucketCombo
                    .SelectedItem?
                    .ToString();

            if (string.IsNullOrWhiteSpace(_currentProfile)
                || string.IsNullOrWhiteSpace(bucket))
            {
                return;
            }

            _currentS3Prefix =
                prefix;

            await LoadFirstFilesPage(bucket, prefix);

            S3FilesGrid.ItemsSource =
                _s3Files;

            UpdateBreadcrumb(
                prefix);

            UpdateSelectionState();

            _ = Dispatcher.BeginInvoke(
                new Action(() => DataGridSortHelper.RefreshColumnWidths(S3FilesGrid)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "S3 file loading error");
        }
    }

    private Border?
        _contextMenuHighlightedBorder;

    // The tree's context menu is a single shared resource (StaticResource,
    // reused by every node's Border), so there's no per-item way to know
    // "the menu is open for me" via a binding/trigger -- track it here
    // instead, off the menu's own PlacementTarget.
    private void
    S3FolderMenu_Opened(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not ContextMenu { PlacementTarget: Border border })
        {
            return;
        }

        _contextMenuHighlightedBorder =
            border;

        border.Background =
            (Brush)FindResource("AccentSoftHoverBrush");
    }

    private void
    S3FolderMenu_Closed(
        object sender,
        RoutedEventArgs e)
    {
        // Clears the local value set above so the Style's IsSearchRoot
        // DataTrigger (or the default Transparent) takes back over,
        // instead of leaving this override stuck on top of it.
        _contextMenuHighlightedBorder?.ClearValue(
            Border.BackgroundProperty);

        _contextMenuHighlightedBorder =
            null;
    }

    private void
S3SearchFromHere_Click(
    object sender,
    RoutedEventArgs e)
    {
        // The menu applies to whichever node was right-clicked, which
        // isn't necessarily S3TreeView.SelectedItem (that's the last
        // left-click) -- use the context menu's own target instead.
        if (_contextMenuHighlightedBorder?.DataContext
            is not S3Node node)
        {
            return;
        }

        ClearSearchRoot(
            _s3Tree);

        node.IsSearchRoot =
            true;

        _s3SearchPrefix =
            node.Prefix;

        SearchScopeText.Text =
            $"Search limited to {node.Name}/";

        SearchScopeChip.Visibility =
            Visibility.Visible;
    }

    private void
S3ClearSearchScope_Click(
    object sender,
    RoutedEventArgs e)
    {
        ClearSearchRoot(
            _s3Tree);

        _s3SearchPrefix =
            null;

        SearchScopeChip.Visibility =
            Visibility.Collapsed;
    }

    private void
ClearSearchRoot(
    IEnumerable<S3Node> nodes)
    {
        foreach (var node
                 in nodes)
        {
            node.IsSearchRoot =
                false;

            ClearSearchRoot(
                node.Children);
        }
    }

    // Redirects the shared top Search bar here instead of running it as
    // its own recursive AWS key search -- now that a folder's files all
    // load at once (no more "Load more"), the instant, no-AWS-call filter
    // below already covers searching by name, and "Search content..."
    // covers going beyond this one folder when that's genuinely needed.
    // No message box here on purpose: it read as "search is broken"
    // rather than "search moved" -- jumping straight into the filter box
    // is the whole redirect, nothing to interrupt it for.
    public void
    RedirectToLocalFilter()
    {
        S3FilterTextBox.Focus();

        S3FilterTextBox.SelectAll();
    }

    // Opens S3ContentSearchWindow, scoped to whichever candidate files
    // make sense right now: if the filter box above the grid is currently
    // narrowing this folder down by name, just the files it's showing
    // (narrowing that down further by content); otherwise every .json/.xml
    // file under the current search prefix, found the same way "search
    // from here" scopes things.
    private async void
    SearchFileContentButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var bucket = BucketCombo.SelectedItem?.ToString();

        if (string.IsNullOrWhiteSpace(_currentProfile) || string.IsNullOrWhiteSpace(bucket))
        {
            return;
        }

        List<S3ObjectItem> candidates;

        try
        {
            var filterText = S3FilterTextBox.Text.Trim();

            if (!string.IsNullOrEmpty(filterText) && _s3Files.Count > 0)
            {
                candidates =
                    _s3Files
                        .Where(f => MatchesLocalFilter(f, filterText))
                        .Where(f => S3Service.ContentSearchableExtensions.Contains(Path.GetExtension(f.Key)))
                        .ToList();
            }
            else
            {
                SearchFileContentButton.IsEnabled = false;

                S3ProgressCard.Visibility = Visibility.Visible;
                SearchProgressBar.IsIndeterminate = true;
                S3LoadingText.Visibility = Visibility.Collapsed;

                var progress =
                    new Progress<int>(page => S3QueueText.Text = $"Listing files for content search... page {page}");

                // Filters to .json/.xml and stops early past the cap
                // checked below -- no point listing further pages of a
                // scope that's going to get rejected as too large anyway.
                candidates =
                    await _s3Service.ListContentSearchCandidates(
                        _currentProfile,
                        bucket,
                        _s3SearchPrefix ?? "",
                        ContentSearchMaxCandidates,
                        progress);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("S3ExplorerView: failed to list candidate files for content search.", ex);

            AppMessageBox.Show(ex.ToString(), "Search content error");

            return;
        }
        finally
        {
            SearchFileContentButton.IsEnabled = true;

            SearchProgressBar.IsIndeterminate = false;
            S3ProgressCard.Visibility = Visibility.Collapsed;
        }

        if (candidates.Count == 0)
        {
            AppMessageBox.Show(
                "No .json/.xml files found in this scope.",
                "Search file content");

            return;
        }

        // A hard ceiling, not just a "are you sure" -- downloading and
        // holding this many files in memory at once isn't something to
        // let through even with confirmation. Right-clicking a more
        // specific folder and choosing "Search from here" narrows the
        // scope down before trying again. The exact count past this point
        // is just wherever ListContentSearchCandidates happened to stop,
        // not the scope's true total, hence "over" rather than "has".
        if (candidates.Count > ContentSearchMaxCandidates)
        {
            AppMessageBox.Show(
                $"This scope has over {ContentSearchMaxCandidates} .json/.xml files -- too many to load for "
                + "a content search. Right-click a more specific folder and choose \"Search from here\" to narrow "
                + "it down first.",
                "Scope too large",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        if (candidates.Count > 100)
        {
            var confirmed =
                AppMessageBox.Show(
                    $"This will download and scan {candidates.Count} files -- that can take a while and "
                    + "use a fair amount of memory. Continue?",
                    "Large scope",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning)
                == MessageBoxResult.Yes;

            if (!confirmed)
            {
                return;
            }
        }

        var window =
            new S3ContentSearchWindow(_s3Service, _currentProfile, bucket, candidates)
            {
                Owner = Window.GetWindow(this)
            };

        window.Show();
    }

    private void
    CancelDownloadButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        CancelSearch();
    }

    public void
    CancelSearch()
    {
        _downloadCancellation?.Cancel();
    }

    private void
    UpdateDownloadProgress(int percent)
    {
        Dispatcher.Invoke(() =>
        {
            S3ProgressCard.Visibility = Visibility.Visible;
            SearchProgressBar.Value = percent;
            S3LoadingText.Visibility = Visibility.Visible;
            S3LoadingText.Text = $"{percent}%";
        });
    }

    private void
    SetS3LoadingState(bool isLoading)
    {
        S3ProgressCard.Visibility = isLoading
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (!isLoading)
        {
            SearchProgressBar.Value = 0;
        }
        S3FilesGrid.IsEnabled = !isLoading;
        S3TreeView.IsEnabled = !isLoading;
        BucketCombo.IsEnabled = !isLoading;
        Cursor = isLoading
                ? Cursors.Wait
                : null;
    }

    private void
    UpdateSelectionState()
    {
        var count =
            S3FilesGrid.SelectedItems.Count;

        S3SelectionCountText.Text =
            count switch
            {
                0 => "",
                1 => "1 file selected",
                _ => $"{count} files selected"
            };

        S3DownloadButton.IsEnabled =
            count > 0;

        S3RenameButton.IsEnabled =
            count > 0;

        S3DeleteButton.IsEnabled =
            count > 0;

        S3DownloadAllButton.IsEnabled =
            _currentS3Prefix != null
            && !string.IsNullOrWhiteSpace(BucketCombo.SelectedItem?.ToString());
    }

    private void
    S3FilesGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        UpdateSelectionState();
    }

    private async void
    S3Refresh_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshCurrentFolder();
    }

    private S3ObjectItem?
GetSelectedS3File()
    {
        return S3FilesGrid
            .SelectedItem
            as S3ObjectItem;
    }

    private List<S3ObjectItem>
GetSelectedS3Files()
    {
        return S3FilesGrid.SelectedItems.Cast<S3ObjectItem>().ToList();
    }

    private async Task
RefreshCurrentFolder()
    {
        if (S3TreeView.SelectedItem
            is not S3Node node)
        {
            return;
        }

        var bucket =
            BucketCombo
                .SelectedItem?
                .ToString();

        if (string.IsNullOrWhiteSpace(bucket))
        {
            return;
        }

        await LoadFirstFilesPage(bucket, node.Prefix);

        UpdateSelectionState();

        _ = Dispatcher.BeginInvoke(
            new Action(() => DataGridSortHelper.RefreshColumnWidths(S3FilesGrid)),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // Shared by RefreshCurrentFolder (tree selection) and NavigateToPrefix
    // (breadcrumb click) -- always the FIRST page of a (new) folder, which
    // is also the one moment it's safe to blow away whatever was loaded
    // before. Keeps paging through ListObjectsV2 (1000 keys per call)
    // itself until there's nothing left on the server, rather than
    // stopping after one page and waiting for a "Load more" click --
    // each page still lands in the grid as it arrives, so a huge folder
    // fills in progressively instead of the UI looking frozen.
    // CancelLoadS3Files_Click lets a huge folder be backed out of early.
    private async Task
    LoadFirstFilesPage(
        string bucket,
        string prefix)
    {
        // A filter left over from whichever folder was open before would
        // otherwise silently hide everything in the new one.
        S3FilterTextBox.Text = "";

        _s3LoadFilesCancellation?.Cancel();
        _s3LoadFilesCancellation = new CancellationTokenSource();
        var cancellationToken = _s3LoadFilesCancellation.Token;

        _s3Files.Clear();

        S3CancelLoadFilesButton.Visibility = Visibility.Visible;

        try
        {
            string? continuationToken = null;

            do
            {
                var page =
                    await _s3Service.GetFiles(
                        _currentProfile!,
                        bucket,
                        prefix,
                        continuationToken,
                        cancellationToken);

                foreach (var file in page.Items)
                {
                    _s3Files.Add(file);
                }

                continuationToken = page.NextContinuationToken;

                UpdateLoadedFilesCountText(stillLoading: continuationToken != null);
            }
            while (continuationToken != null);
        }
        catch (OperationCanceledException)
        {
            Logger.Debug($"S3ExplorerView: file listing cancelled ({_s3Files.Count} file(s) loaded so far).");
        }
        finally
        {
            _s3LoadFilesCancellation = null;

            S3CancelLoadFilesButton.Visibility = Visibility.Collapsed;

            UpdateLoadedFilesCountText();
        }
    }

    private void
    UpdateLoadedFilesCountText(
        bool stillLoading = false)
    {
        var countText = _s3Files.Count == 1 ? "1 file loaded" : $"{_s3Files.Count} files loaded";

        S3FilesLoadedCountText.Text = stillLoading ? $"{countText}..." : countText;
    }

    private void
    CancelLoadS3Files_Click(
        object sender,
        RoutedEventArgs e) =>
        _s3LoadFilesCancellation?.Cancel();

    // Filters whatever's currently loaded for this folder -- instant, no
    // AWS call -- which is what the shared top Search bar now redirects
    // to (RedirectToLocalFilter) instead of running its own recursive
    // search. "Search content..." reads this same text to scope itself to
    // whatever this is currently showing.
    private void
    S3FilterTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        var view = CollectionViewSource.GetDefaultView(_s3Files);
        var filterText = S3FilterTextBox.Text.Trim();

        view.Filter =
            string.IsNullOrEmpty(filterText)
                ? null
                : item => item is S3ObjectItem file && MatchesLocalFilter(file, filterText);
    }

    private static bool
    MatchesLocalFilter(
        S3ObjectItem file,
        string filterText) =>
        file.Name.Contains(filterText, StringComparison.OrdinalIgnoreCase);

    private async Task
OpenS3File(
    S3ObjectItem file)
    {
        if (_isOpeningS3File)
        {
            return;
        }

        var bucket =
            BucketCombo
                .SelectedItem?
                .ToString();

        if (string.IsNullOrWhiteSpace(
                _currentProfile)
            ||
            string.IsNullOrWhiteSpace(
                bucket))
        {
            return;
        }

        _isOpeningS3File =
            true;

        SetS3LoadingState(
            true);

        try
        {
            var progress =
                new Progress<int>(
                    percent =>
                    {
                        UpdateDownloadProgress(
                            percent);
                    });

            var extension =
    Path.GetExtension(
        file.Key)
    .ToLowerInvariant();

            if (extension == ".zip"
                ||
                extension == ".7z"
                ||
                extension == ".rar")
            {
                // GetFileContent would otherwise download this same file
                // first (just to notice it's an archive and give up), then
                // this call downloads it again from scratch with no
                // progress reporting at all for that second pass -- on a
                // large archive the progress bar sat frozen at 100% while
                // the app kept working, which looked exactly like a hang.
                // Going straight here downloads it once, with progress the
                // whole way through.
                var items =
                    await _s3Service
                        .GetArchiveEntries(
                            _currentProfile,
                            bucket,
                            file.Key,
                            progress);

                SetS3LoadingState(
                    false);

                if (_archiveExplorer
    != null)
                {
                    _archiveExplorer
                        .Activate();

                    _archiveExplorer
                        .Focus();

                    return;
                }

                _archiveExplorer =
                    new ArchiveExplorerWindow(
                        items,
                        _currentProfile,
                        bucket);

                // No Owner: this window stays open (and independently
                // minimizable/movable) even if the main window is
                // minimized or moved.
                _archiveExplorer.Closed +=
                    (_, __) =>
                    {
                        _archiveExplorer =
                            null;
                    };

                _archiveExplorer.Show();

                return;
            }

            if (file.Size > S3Service.MaxTextFileSize)
            {
                AppMessageBox.Show(
                    $"This file is {FormatBytes(file.Size)}, over the "
                    + $"{FormatBytes(S3Service.MaxTextFileSize)} limit for "
                    + "previewing as text. Download it instead.",
                    "Open file");

                return;
            }

            var content =
                await _s3Service
                    .GetFileContent(
                        _currentProfile,
                        bucket,
                        file.Key,
                        progress);

            if (string.IsNullOrWhiteSpace(
                    content))
            {
                return;
            }

            SetS3LoadingState(
                false);

            var viewer =
                new FileViewerWindow(
                    file.Name,
                    content,
                    file.Key);

            viewer.Show();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "S3 file open error");
        }
        finally
        {
            SetS3LoadingState(
                false);

            _isOpeningS3File =
                false;
        }
    }

    private async void
S3FilesGrid_DoubleClick(
    object sender,
    MouseButtonEventArgs e)
    {
        var row =
            ItemsControl
                .ContainerFromElement(
                    S3FilesGrid,
                    e.OriginalSource
                        as DependencyObject)
            as DataGridRow;

        if (row?.Item
            is not S3ObjectItem file)
        {
            return;
        }

        await OpenS3File(
            file);
    }

    private async void
 S3OpenFile_Click(
     object sender,
     RoutedEventArgs e)
    {
        var file =
            GetSelectedS3File();

        if (file == null)
        {
            return;
        }

        await OpenS3File(
            file);
    }

    private async void
 S3DownloadFile_Click(
     object sender,
     RoutedEventArgs e)
    {
        var files =
            GetSelectedS3Files();

        if (!files.Any())
        {
            AppMessageBox.Show(
                "Select at least one file to download.",
                "Download");

            return;
        }

        var bucket =
            BucketCombo
                .SelectedItem?
                .ToString();

        if (string.IsNullOrWhiteSpace(
                _currentProfile)
            ||
            string.IsNullOrWhiteSpace(
                bucket))
        {
            return;
        }

        // A single file keeps the plain "straight into the Downloads
        // folder" flow -- zipping one file would only add a step. Two or
        // more get zipped into a single archive instead, since saving
        // each one individually is exactly what was reported as painful.
        if (files.Count == 1)
        {
            await DownloadSingleFile(
                bucket,
                files[0]);

            return;
        }

        var folderName =
            string.IsNullOrEmpty(_currentS3Prefix)
                ? bucket
                : _currentS3Prefix!
                    .TrimEnd('/')
                    .Split('/')
                    .Last();

        await DownloadFilesAsZip(
            bucket,
            files
                .Select(f => (f.Key, f.Name, f.Size))
                .ToList(),
            $"{folderName} files ({files.Count}).zip");
    }

    private async Task
    DownloadSingleFile(
        string bucket,
        S3ObjectItem file)
    {
        var downloadFolder =
            Path.Combine(
                Environment
                    .GetFolderPath(
                        Environment
                            .SpecialFolder
                            .UserProfile),
                "Downloads",
                "KubaToolKit");

        Directory.CreateDirectory(
            downloadFolder);

        var localPath =
            Path.Combine(
                downloadFolder,
                file.Name);

        try
        {
            // Dispose whatever the previous download left behind before
            // replacing it -- otherwise it's just an unreferenced handle
            // leaking until the view itself is torn down.
            _downloadCancellation
                ?.Dispose();

            _downloadCancellation =
                new CancellationTokenSource();

            SetS3LoadingState(
                true);

            S3QueueText.Text =
                $"1/1  •  {file.Name}";

            var progress =
                new Progress<int>(
                    percent =>
                    {
                        UpdateDownloadProgress(
                            percent);
                    });

            await _s3Service
                .DownloadFile(
                    _currentProfile!,
                    bucket,
                    file.Key,
                    localPath,
                    progress,
                    _downloadCancellation
                        .Token);
        }
        catch (
            OperationCanceledException)
        {
            // The partially-written file would otherwise sit in Downloads
            // looking complete -- same risk DownloadFilesAsZip already
            // guards against for its own zip.
            try
            {
                File.Delete(
                    localPath);
            }
            catch
            {
            }
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Download error");
        }
        finally
        {
            // Cleared so the next, unrelated download never inherits this
            // one's (possibly already-cancelled) token.
            _downloadCancellation
                ?.Dispose();

            _downloadCancellation =
                null;

            SetS3LoadingState(
                false);
        }
    }

    private async void
    S3DownloadAll_Click(
        object sender,
        RoutedEventArgs e)
    {
        var bucket =
            BucketCombo
                .SelectedItem?
                .ToString();

        if (string.IsNullOrWhiteSpace(_currentProfile)
            || string.IsNullOrWhiteSpace(bucket)
            || _currentS3Prefix == null)
        {
            return;
        }

        var folderName =
            string.IsNullOrEmpty(_currentS3Prefix)
                ? bucket
                : _currentS3Prefix
                    .TrimEnd('/')
                    .Split('/')
                    .Last();

        await DownloadFolderAsZip(
            bucket,
            _currentS3Prefix,
            $"{folderName}.zip");
    }

    private async void
    S3DownloadFolderZip_Click(
        object sender,
        RoutedEventArgs e)
    {
        // The menu applies to whichever node was right-clicked, same as
        // S3SearchFromHere_Click above.
        if (_contextMenuHighlightedBorder?.DataContext
            is not S3Node node)
        {
            return;
        }

        var bucket =
            BucketCombo
                .SelectedItem?
                .ToString();

        if (string.IsNullOrWhiteSpace(_currentProfile)
            || string.IsNullOrWhiteSpace(bucket))
        {
            return;
        }

        await DownloadFolderAsZip(
            bucket,
            node.Prefix,
            $"{node.Name}.zip");
    }

    // Shared by the "Download All" toolbar button (current folder) and
    // the tree's "Download this folder (zip)" menu item (any folder,
    // whether it's the one currently open or not). Lists everything
    // under the prefix first (can take a few pages for a large folder,
    // hence the indeterminate bar while that's happening), then streams
    // it all into one zip.
    private async Task
    DownloadFolderAsZip(
        string bucket,
        string prefix,
        string suggestedZipName)
    {
        try
        {
            // Dispose whatever the previous download left behind before
            // replacing it -- otherwise it's just an unreferenced handle
            // leaking until the view itself is torn down.
            _downloadCancellation?.Dispose();

            _downloadCancellation =
                new CancellationTokenSource();

            SetS3LoadingState(true);

            SearchProgressBar.IsIndeterminate = true;
            S3QueueText.Text = "Listing files...";
            S3LoadingText.Text = "";

            var objects =
                await _s3Service.ListAllObjectsRecursive(
                    _currentProfile!,
                    bucket,
                    prefix,
                    _downloadCancellation.Token);

            SearchProgressBar.IsIndeterminate = false;

            if (objects.Count == 0)
            {
                AppMessageBox.Show(
                    "This folder has no files to download.",
                    "Download folder");

                return;
            }

            // Recursing into a folder can turn one click into thousands of
            // files -- most dangerously at the bucket root, where "Download
            // All" would otherwise silently start pulling down the entire
            // bucket.
            var totalBytes = objects.Sum(o => o.Size);

            const long MaxZipBytes = 1024L * 1024 * 1024; // 1 GB

            if (totalBytes > MaxZipBytes)
            {
                AppMessageBox.Show(
                    $"This folder is {FormatBytes(totalBytes)} ({objects.Count} file(s)), "
                    + "over the 1 GB limit for a single zip download. "
                    + "Pick a smaller subfolder, or select individual files instead.",
                    "Download folder");

                return;
            }

            // Still worth a chance to back out below the hard limit --
            // showing what was actually found before anything is fetched.
            var confirmed =
                AppMessageBox.Show(
                    $"This will download {objects.Count} file(s) "
                    + $"({FormatBytes(totalBytes)}) into one zip.\n\nContinue?",
                    "Download folder",
                    MessageBoxButton.YesNo)
                == MessageBoxResult.Yes;

            if (!confirmed)
            {
                return;
            }

            var files =
                objects
                    .Select(o => (
                        o.Key,
                        RelativePath: o.Key.StartsWith(prefix)
                            ? o.Key[prefix.Length..]
                            : o.Key,
                        o.Size))
                    .ToList();

            await DownloadFilesAsZip(
                bucket,
                files,
                suggestedZipName);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Download error");
        }
        finally
        {
            // Cleared so the next, unrelated download never inherits this
            // one's (possibly already-cancelled) token. If this call ran
            // the nested DownloadFilesAsZip below, that's already cleared
            // it by this point, and clearing it again here is a no-op.
            _downloadCancellation?.Dispose();

            _downloadCancellation = null;

            SearchProgressBar.IsIndeterminate = false;

            SetS3LoadingState(false);
        }
    }

    // Shared by the multi-selection zip download and DownloadFolderAsZip
    // -- asks where to save, then streams every (key, relativePath) pair
    // straight into that one zip with live per-file progress.
    private async Task
    DownloadFilesAsZip(
        string bucket,
        List<(string Key, string RelativePath, long Size)> files,
        string suggestedZipName)
    {
        var downloadFolder =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads",
                "KubaToolKit");

        Directory.CreateDirectory(downloadFolder);

        var dialog =
            new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Zip archive (*.zip)|*.zip",
                FileName = suggestedZipName,
                InitialDirectory = downloadFolder
            };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _downloadCancellation ??=
                new CancellationTokenSource();

            SetS3LoadingState(true);

            var progress =
                new Progress<ZipDownloadProgress>(UpdateZipProgress);

            await _s3Service.DownloadAsZip(
                _currentProfile!,
                bucket,
                files,
                dialog.FileName,
                progress,
                _downloadCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // The partial zip left behind by a cancelled download would
            // otherwise look like a complete (if small) archive.
            try
            {
                File.Delete(dialog.FileName);
            }
            catch
            {
            }
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Download error");
        }
        finally
        {
            // Cleared so the next, unrelated download never inherits this
            // one's (possibly already-cancelled) token -- whether this was
            // the direct multi-selection call or the nested one from
            // DownloadFolderAsZip, there's nothing left afterward that
            // still needs it.
            _downloadCancellation?.Dispose();

            _downloadCancellation = null;

            SetS3LoadingState(false);
        }
    }

    private static string
    FormatBytes(
        long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024d:0.0} KB";
        }

        if (bytes < 1024L * 1024 * 1024)
        {
            return $"{bytes / 1024d / 1024d:0.0} MB";
        }

        return $"{bytes / 1024d / 1024d / 1024d:0.00} GB";
    }

    private void
    UpdateZipProgress(
        ZipDownloadProgress progress)
    {
        Dispatcher.Invoke(() =>
        {
            S3ProgressCard.Visibility = Visibility.Visible;
            SearchProgressBar.Value = progress.OverallPercent;
            S3QueueText.Text =
                $"{progress.FileIndex}/{progress.FileCount}  •  {progress.FileName}";
            S3LoadingText.Visibility = Visibility.Visible;
            S3LoadingText.Text = $"{progress.OverallPercent}%";
        });
    }

    private async void
S3RenameFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var file =
                GetSelectedS3File();

            if (file == null)
            {
                return;
            }

            var newName =
                InputDialogWindow.Show(
                    Window.GetWindow(this),
                    "Rename S3 file",
                    "New file name",
                    file.Name,
                    "Rename");

            if (string.IsNullOrWhiteSpace(
                    newName))
            {
                return;
            }

            var bucket =
                BucketCombo
                    .SelectedItem?
                    .ToString();

            await _s3Service
                .RenameFile(
                    _currentProfile!,
                    bucket!,
                    file.Key,
                    newName);

            AppMessageBox.Show(
                "File renamed.");

            await RefreshCurrentFolder();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                ex.ToString(),
                "Rename error");
        }
    }

    private async void
S3DeleteFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = GetSelectedS3File();
            if (file == null)
            {
                return;
            }

            var bucket = BucketCombo.SelectedItem?.ToString();

            // Other systems can rely on a folder/prefix existing at all
            // (listing it, writing new files into it) without expecting
            // S3's own "folders are just key prefixes" quirk -- deleting
            // the one file left in it makes the prefix vanish with
            // nothing to warn them it ever did. Worth a stronger prompt
            // here, since by the time that shows up as an error somewhere
            // else there's nothing left in S3 to point back at this.
            var isLastFile =
                await _s3Service.IsLastFileInFolder(_currentProfile!, bucket!, file.Key);

            var confirm =
                AppMessageBox.Show(
                    isLastFile
                        ? $"Delete '{file.Name}' ? It's the last file in this folder -- other "
                            + "systems expecting the folder to still exist may break once it's empty."
                        : $"Delete '{file.Name}' ?",
                    "Confirm delete",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            await _s3Service.DeleteFile(_currentProfile!, bucket!, file.Key);
            await RefreshCurrentFolder();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.ToString(), "Delete error");
        }
    }

    private async void
S3FilesGrid_Drop(
    object sender,
    DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(
                DataFormats.FileDrop))
        {
            return;
        }

        S3DropOverlay.Visibility =
    Visibility.Collapsed;

        var files =
            (string[])e.Data.GetData(
                DataFormats.FileDrop);

        const long maxSize =
            100L * 1024 * 1024;

        long totalSize = 0;

        foreach (var file in files)
        {
            var info =
                new FileInfo(file);

            if (info.Length > maxSize)
            {
                AppMessageBox.Show(
                    $"{info.Name} is larger than 100 Mo.",
                    "Upload",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            totalSize += info.Length;
        }

        if (totalSize > maxSize)
        {
            AppMessageBox.Show(
                "Total upload size exceeds 100 Mo.",
                "Upload",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        var sizeMb =
            totalSize / 1024d / 1024d;

        var result =
            AppMessageBox.Show(
                $"Upload {files.Length} file(s)\n\n" +
                $"Total size : {sizeMb:F2} Mo\n\n" +
                $"Continue ?",
                "Confirm upload",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        var bucket =
            BucketCombo.SelectedItem?.ToString();

        if (string.IsNullOrWhiteSpace(_currentProfile)
            || string.IsNullOrWhiteSpace(bucket))
        {
            AppMessageBox.Show(
                "No profile or bucket selected.");

            return;
        }

        var firstFile =
            files[0];

        var fileName =
            Path.GetFileName(firstFile);

        await _s3Service.UploadFile(
    _currentProfile,
    bucket,
    _currentS3Prefix + fileName,
    firstFile);

        await RefreshCurrentFolder();

        AppMessageBox.Show(
            "Upload completed.");
    }

    private void
    S3FilesGrid_DragOver(
        object sender,
        DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;

            S3DropDestinationText.Text =
                string.IsNullOrEmpty(_currentS3Prefix)
                    ? BucketCombo.SelectedItem?.ToString() ?? ""
                    : _currentS3Prefix;

            S3DropOverlay.Visibility =
                Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;

            S3DropOverlay.Visibility =
                Visibility.Collapsed;
        }

        e.Handled = true;
    }

    private void
S3FilesGrid_DragLeave(
    object sender,
    DragEventArgs e)
    {
        S3DropOverlay.Visibility =
            Visibility.Collapsed;
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "S3 Explorer",
                Summary = "Browse, search, and download files in an S3 bucket.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "NAVIGATION",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Folder", Description = "S3 has no real folders -- just key prefixes shown as one." },
                            new() { Term = "Filter Loaded Files", Description = "Filters the files already loaded in this folder, by name." },
                            new() { Term = "Search from here", Description = "Right-click a folder to scope later searches to it." }
                        }
                    },
                    new()
                    {
                        Heading = "CONTENT SEARCH",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Search content...", Description = "Opens a window that loads .json/.xml files into memory, then searches live, like Ctrl+F." },
                            new() { Term = "2000-file cap", Description = "Too many candidate files to load -- narrow the scope first." }
                        }
                    },
                    new()
                    {
                        Heading = "DOWNLOADS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Zip download", Description = "A whole folder or several selected files, bundled into one zip." },
                            new() { Term = "Last file warning", Description = "Deleting a folder's only real file makes that folder vanish from S3." }
                        }
                    }
                }
            });
    }
}
