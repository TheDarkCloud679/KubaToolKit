using KubaToolKit.Modules.S3Explorer.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KubaToolKit.Modules.S3Explorer;

// Loads every candidate file's content into memory once, then searches
// that in-memory set live as the user types -- no AWS call per keystroke,
// just a plain substring check against what's already downloaded. Opened
// from S3ExplorerView's "Search content..." button, scoped either to the
// current name-search results (if any) or every .json/.xml file under the
// current search prefix.
public partial class S3ContentSearchWindow
    : Window
{
    private readonly S3Service _s3Service;
    private readonly string _profile;
    private readonly string _bucket;
    private readonly List<S3ObjectItem> _candidates;

    private readonly List<(S3ObjectItem Item, string Content)> _loadedFiles = new();
    private readonly ObservableCollection<ContentSearchResultRow> _results = new();

    private CancellationTokenSource? _loadCancellation;

    public S3ContentSearchWindow(
        S3Service s3Service,
        string profile,
        string bucket,
        List<S3ObjectItem> candidates)
    {
        InitializeComponent();

        _s3Service = s3Service;
        _profile = profile;
        _bucket = bucket;
        _candidates = candidates;

        ResultsGrid.ItemsSource = _results;

        Loaded += async (_, _) => await LoadFilesAsync();
    }

    private async Task
    LoadFilesAsync()
    {
        _loadCancellation = new CancellationTokenSource();

        LoadProgressBar.Visibility = Visibility.Visible;
        CancelLoadButton.Visibility = Visibility.Visible;

        try
        {
            var progress =
                new Progress<int>(
                    count =>
                    {
                        StatusText.Text = $"Loading files... {count}/{_candidates.Count}";

                        LoadProgressBar.Value =
                            _candidates.Count == 0 ? 0 : count * 100.0 / _candidates.Count;
                    });

            var loaded =
                await _s3Service.LoadFileContents(
                    _profile,
                    _bucket,
                    _candidates,
                    progress,
                    _loadCancellation.Token);

            _loadedFiles.AddRange(loaded);

            StatusText.Text =
                _loadedFiles.Count == 1
                    ? "1 file loaded in memory."
                    : $"{_loadedFiles.Count} files loaded in memory.";
        }
        catch (OperationCanceledException)
        {
            Logger.Debug($"S3ContentSearchWindow: load cancelled, {_loadedFiles.Count} file(s) loaded so far.");

            StatusText.Text = $"Cancelled -- {_loadedFiles.Count} file(s) loaded in memory.";
        }
        catch (Exception ex)
        {
            Logger.Error("S3ContentSearchWindow: failed to load files.", ex);

            AppMessageBox.Show(ex.ToString(), "Load error");
        }
        finally
        {
            LoadProgressBar.Visibility = Visibility.Collapsed;
            CancelLoadButton.Visibility = Visibility.Collapsed;

            _loadCancellation = null;

            SearchBox.IsEnabled = true;
            SearchBox.Focus();
        }
    }

    private void
    CancelLoad_Click(
        object sender,
        RoutedEventArgs e) =>
        _loadCancellation?.Cancel();

    // Recomputed from scratch on every keystroke -- it's a plain in-memory
    // substring scan over however many files got loaded, fast enough not
    // to need debouncing for the file counts this is meant for.
    private void
    SearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        var searchText = SearchBox.Text;

        _results.Clear();

        if (string.IsNullOrWhiteSpace(searchText))
        {
            ResultsCountText.Text = "";

            return;
        }

        foreach (var (item, content) in _loadedFiles)
        {
            var matchCount = CountOccurrences(content, searchText);

            if (matchCount == 0)
            {
                continue;
            }

            _results.Add(
                new ContentSearchResultRow
                {
                    Name = item.Name,
                    Key = item.Key,
                    MatchCount = matchCount,
                    Snippet = BuildSnippet(content, searchText)
                });
        }

        ResultsCountText.Text =
            _results.Count == 1 ? "1 file matches" : $"{_results.Count} files match";
    }

    private static int
    CountOccurrences(
        string content,
        string searchText)
    {
        var count = 0;
        var index = 0;

        while ((index = content.IndexOf(searchText, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            index += searchText.Length;
        }

        return count;
    }

    // A short window of text around the first match, so a result row gives
    // some idea of what matched without having to open the file -- same
    // "..." ellipsis convention as a search engine snippet.
    private static string
    BuildSnippet(
        string content,
        string searchText)
    {
        const int contextChars = 40;

        var index = content.IndexOf(searchText, StringComparison.OrdinalIgnoreCase);

        if (index < 0)
        {
            return "";
        }

        var start = Math.Max(0, index - contextChars);
        var end = Math.Min(content.Length, index + searchText.Length + contextChars);

        var snippet =
            content.Substring(start, end - start)
                .Replace('\n', ' ')
                .Replace('\r', ' ');

        return (start > 0 ? "..." : "") + snippet + (end < content.Length ? "..." : "");
    }

    private void
    ResultsGrid_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not ContentSearchResultRow row)
        {
            return;
        }

        var loaded = _loadedFiles.FirstOrDefault(f => f.Item.Key == row.Key);

        if (loaded.Item == null)
        {
            return;
        }

        new FileViewerWindow(row.Name, loaded.Content, row.Key, SearchBox.Text).Show();
    }
}
