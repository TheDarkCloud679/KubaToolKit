using KubaToolKit.Modules.ApiClient.Models;
using KubaToolKit.Shared.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KubaToolKit.Shared.Windows;

namespace KubaToolKit.Modules.ApiClient;

public partial class ApiClientView
    : UserControl
{
    private readonly ApiClientService _apiClientService = new();
    private readonly CollectionStorageService _collectionStorage = new();
    private readonly ObservableCollection<HeaderItem> _headers = new();
    private readonly ObservableCollection<HeaderItem> _params = new();
    private readonly ObservableCollection<HeaderItem> _pathVariables = new();
    private readonly ObservableCollection<HeaderItem> _autoHeaders = new();
    private readonly ObservableCollection<HeaderItem> _bodyFormData = new();
    private readonly ObservableCollection<HeaderItem> _bodyUrlEncoded = new();
    private readonly ObservableCollection<HeaderItem> _extractions = new();
    private readonly ObservableCollection<CollectionNode> _collections = new();
    private CancellationTokenSource? _sendCancellation;
    private CancellationTokenSource? _getTokenCancellation;
    private bool _syncingUrlAndParams;
    private bool _collectionsSortDescending;
    private bool _showAutoHeaders = true;
    private string? _binaryFilePath;
    private string _lastResponseBody = "";
    private string _selectedMethod = "GET";

    private static readonly string[] KnownHttpMethods =
        { "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS" };

    private CollectionNode? _currentRequestNode;

    // Runtime-only (not persisted): real token expiry per environment,
    // keyed by EnvironmentSet.FilePath, computed from the "Get Token"
    // response's expires_in/expiresIn field. Drives GetTokenButton's color.
    private readonly Dictionary<string, DateTime?> _tokenExpiryUtc = new();

    public ApiClientView()
    {
        Logger.Debug("ApiClientView: InitializeComponent.");

        InitializeComponent();

        HeadersGrid.ItemsSource = _headers;
        ParamsGrid.ItemsSource = _params;
        PathVariablesGrid.ItemsSource = _pathVariables;
        AutoHeadersGrid.ItemsSource = _autoHeaders;
        BodyFormGrid.ItemsSource = _bodyFormData;
        ExtractionsGrid.ItemsSource = _extractions;
        CollectionsTreeView.ItemsSource = _collections;

        _headers.CollectionChanged += (_, __) => RefreshAutoHeaders();
        _bodyFormData.CollectionChanged += (_, __) => RefreshAutoHeaders();
        _bodyUrlEncoded.CollectionChanged += (_, __) => RefreshAutoHeaders();

        UrlTextBox.TextChanged += (_, __) => SyncParamsFromUrl();
        UrlTextBox.TextChanged += (_, __) => SyncPathVariablesFromUrl();
        UrlTextBox.TextChanged += (_, __) => RefreshAutoHeaders();

        LoadCollectionsAndEnvironments(_collectionStorage.LoadLastEnvironmentName());

        UpdateMethodButtonAppearance();

        RefreshAutoHeaders();

        Logger.Debug("ApiClientView: constructor finished.");
    }

    private string
    GetSelectedBodyMode()
    {
        if (BodyNoneRadio?.IsChecked == true) return "none";
        if (BodyFormDataRadio?.IsChecked == true) return "formdata";
        if (BodyUrlEncodedRadio?.IsChecked == true) return "urlencoded";
        if (BodyBinaryRadio?.IsChecked == true) return "binary";
        if (BodyGraphQlRadio?.IsChecked == true) return "graphql";
        return "raw";
    }

    private string
    GetRawContentType() =>
        ((RawContentTypeCombo?.SelectedItem as ComboBoxItem)?.Content as string) switch
        {
            "Text" => "text/plain",
            "JavaScript" => "application/javascript",
            "HTML" => "text/html",
            "XML" => "application/xml",
            _ => "application/json"
        };

    // ParamsTabRadio has IsChecked="True" in XAML so Params opens by
    // default -- that fires this Checked handler once during
    // InitializeComponent, before the *TabContent panels declared later in
    // the same XAML are wired up yet. The null guard skips that first,
    // premature call; the real initial state comes from the panels'
    // own XAML-default Visibility instead (same fix as the
    // FileViewerWindow/JsonViewerWindow Cards-view crash earlier).
    private void
    RequestConfigTab_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (ParamsTabContent == null)
        {
            return;
        }

        ParamsTabContent.Visibility =
            ParamsTabRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        HeadersTabContent.Visibility =
            HeadersTabRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        BodyTabContent.Visibility =
            BodyTabRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        ExtractionTabContent.Visibility =
            ExtractionTabRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void
    BodyMode_Checked(
        object sender,
        RoutedEventArgs e)
    {
        if (BodyNonePanel == null)
        {
            return;
        }

        var mode = GetSelectedBodyMode();

        BodyNonePanel.Visibility =
            mode == "none" ? Visibility.Visible : Visibility.Collapsed;

        BodyFormPanel.Visibility =
            mode is "formdata" or "urlencoded" ? Visibility.Visible : Visibility.Collapsed;

        BodyRawPanel.Visibility =
            mode == "raw" ? Visibility.Visible : Visibility.Collapsed;

        BodyBinaryPanel.Visibility =
            mode == "binary" ? Visibility.Visible : Visibility.Collapsed;

        BodyGraphQlPanel.Visibility =
            mode == "graphql" ? Visibility.Visible : Visibility.Collapsed;

        if (mode == "formdata")
        {
            BodyFormGrid.ItemsSource = _bodyFormData;
        }
        else if (mode == "urlencoded")
        {
            BodyFormGrid.ItemsSource = _bodyUrlEncoded;
        }

        RefreshAutoHeaders();
    }

    private void
    AddBodyFormRow_Click(
        object sender,
        RoutedEventArgs e)
    {
        (GetSelectedBodyMode() == "urlencoded" ? _bodyUrlEncoded : _bodyFormData)
            .Add(new HeaderItem());
    }

    private void
    AddExtractionRow_Click(
        object sender,
        RoutedEventArgs e)
    {
        _extractions.Add(new HeaderItem());
    }

    private void
    SelectBinaryFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog();

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        _binaryFilePath = dialog.FileName;
        BinaryFilePathText.Text = dialog.FileName;

        RefreshAutoHeaders();
    }

    private void
    RawContentTypeCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        RefreshAutoHeaders();
    }

    private void
    GraphQlQueryTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        RefreshAutoHeaders();
    }

    private void
    AddParamRow_Click(
        object sender,
        RoutedEventArgs e)
    {
        _params.Add(new HeaderItem());
    }

    private void
    AddHeaderRow_Click(
        object sender,
        RoutedEventArgs e)
    {
        _headers.Add(new HeaderItem());
    }

    private void
    DeleteHeaderItemRow_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button
            || button.DataContext is not HeaderItem item)
        {
            return;
        }

        if (DataGridSortHelper.FindAncestor<DataGrid>(button) is not { } grid)
        {
            return;
        }

        (grid.ItemsSource as ObservableCollection<HeaderItem>)?.Remove(item);

        if (grid == HeadersGrid)
        {
            RefreshAutoHeaders();
        }
        else if (grid == ParamsGrid)
        {
            SyncUrlFromParams();
        }
    }

    private void
    HeadersGrid_LostFocus(
        object sender,
        RoutedEventArgs e)
    {
        RefreshAutoHeaders();
    }

    private void
    MethodButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        MethodPopup.IsOpen = !MethodPopup.IsOpen;
    }

    private void
    PickMethod_Click(
        object sender,
        RoutedEventArgs e)
    {
        _selectedMethod = (string)((Button)sender).Tag;

        UpdateMethodButtonAppearance();

        MethodPopup.IsOpen = false;

        RefreshAutoHeaders();
    }

    // Mirrors HttpMethodBadgeBackgroundConverter/ForegroundConverter (same
    // HttpMethodColors mapping as the collections tree's method badges),
    // applied imperatively since MethodButton's color isn't driven by a
    // bound data item -- just the locally-tracked _selectedMethod.
    private void
    UpdateMethodButtonAppearance()
    {
        var color = HttpMethodColors.Get(_selectedMethod);

        var background = new SolidColorBrush(Color.FromArgb(36, color.R, color.G, color.B));
        background.Freeze();

        var foreground = new SolidColorBrush(color);
        foreground.Freeze();

        MethodButton.Background = background;
        MethodButtonText.Foreground = foreground;
        MethodButtonText.Text = _selectedMethod;
    }

    private void
    BodyTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        RefreshAutoHeaders();
    }

    private void
    ToggleAutoHeaders_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        _showAutoHeaders = !_showAutoHeaders;

        AutoHeadersGridContainer.Visibility =
            _showAutoHeaders ? Visibility.Visible : Visibility.Collapsed;

        ToggleAutoHeadersText.Text =
            _showAutoHeaders
                ? "Hide"
                : "Show";
    }

    private void
    RefreshAutoHeaders()
    {
        if (HeadersGrid == null)
        {
            return;
        }

        _autoHeaders.Clear();

        bool Has(string key) =>
            _headers.Any(h =>
                h.Enabled
                && string.Equals(h.Key, key, StringComparison.OrdinalIgnoreCase));

        var resolvedAuth = ResolveAuthConfigForSend();

        switch (resolvedAuth.Type)
        {
            case AuthType.Bearer:

                if (!Has("Authorization"))
                {
                    var value =
                        string.IsNullOrWhiteSpace(resolvedAuth.BearerToken)
                            ? "Bearer <computed on send>"
                            : "Bearer " + Mask(resolvedAuth.BearerToken);

                    _autoHeaders.Add(new HeaderItem { Key = "Authorization", Value = value });
                }

                break;

            case AuthType.Basic:

                if (!Has("Authorization"))
                {
                    var value =
                        string.IsNullOrWhiteSpace(resolvedAuth.Username)
                        && string.IsNullOrEmpty(resolvedAuth.Password)
                            ? "Basic <computed on send>"
                            : "Basic " + Mask($"{resolvedAuth.Username}:{resolvedAuth.Password}");

                    _autoHeaders.Add(new HeaderItem { Key = "Authorization", Value = value });
                }

                break;

            case AuthType.ApiKey:

                var keyName =
                    string.IsNullOrWhiteSpace(resolvedAuth.ApiKeyName)
                        ? "Authorization"
                        : resolvedAuth.ApiKeyName;

                if (!Has(keyName))
                {
                    var value =
                        string.IsNullOrEmpty(resolvedAuth.ApiKeyValue)
                            ? "<computed on send>"
                            : Mask(resolvedAuth.ApiKeyValue);

                    _autoHeaders.Add(new HeaderItem { Key = keyName, Value = value });
                }

                break;
        }

        foreach (var header in
                 _currentRequestNode?.Parent?.ResolveInheritedDefaultHeaders()
                 ?? new List<HeaderItem>())
        {
            if (!Has(header.Key))
            {
                _autoHeaders.Add(
                    new HeaderItem { Key = header.Key, Value = header.Value });
            }
        }

        var method = _selectedMethod;

        var mode = GetSelectedBodyMode();

        bool hasBody =
            ApiClientService.AllowsBody(method)
            && mode switch
            {
                "none" => false,
                "formdata" => _bodyFormData.Any(f => f.Enabled && !string.IsNullOrWhiteSpace(f.Key)),
                "urlencoded" => _bodyUrlEncoded.Any(f => f.Enabled && !string.IsNullOrWhiteSpace(f.Key)),
                "binary" => !string.IsNullOrWhiteSpace(_binaryFilePath),
                "graphql" => !string.IsNullOrWhiteSpace(GraphQlQueryTextBox?.Text),
                _ => !string.IsNullOrEmpty(BodyTextBox?.Text)
            };

        if (hasBody && !Has("Content-Type"))
        {
            var contentType = mode switch
            {
                "formdata" => "multipart/form-data; boundary=<computed on send>",
                "urlencoded" => "application/x-www-form-urlencoded",
                "binary" => "application/octet-stream",
                "graphql" => "application/json",
                _ => GetRawContentType()
            };

            _autoHeaders.Add(
                new HeaderItem { Key = "Content-Type", Value = contentType });
        }

        if (hasBody)
        {
            _autoHeaders.Add(
                new HeaderItem { Key = "Content-Length", Value = "<computed on send>" });
        }

        if (!Has("Host"))
        {
            var host =
                Uri.TryCreate(UrlTextBox?.Text, UriKind.Absolute, out var uri)
                    ? uri.Host
                    : null;

            _autoHeaders.Add(
                new HeaderItem { Key = "Host", Value = host ?? "<computed on send>" });
        }

        if (!Has("User-Agent"))
        {
            _autoHeaders.Add(
                new HeaderItem { Key = "User-Agent", Value = "KubaToolKit/1.0" });
        }

        if (!Has("Accept"))
        {
            _autoHeaders.Add(
                new HeaderItem { Key = "Accept", Value = "*/*" });
        }

        if (!Has("Accept-Encoding"))
        {
            _autoHeaders.Add(
                new HeaderItem { Key = "Accept-Encoding", Value = "gzip, deflate, br" });
        }

        if (!Has("Connection"))
        {
            _autoHeaders.Add(
                new HeaderItem { Key = "Connection", Value = "keep-alive" });
        }
    }

    private static string
    Mask(
        string? value) =>
        string.IsNullOrEmpty(value) ? "" : new string('•', Math.Clamp(value.Length, 8, 24));

    private void
    AuthField_Changed(
        object sender,
        RoutedEventArgs e)
    {
        RefreshAutoHeaders();
    }

    private void
    CollectionsHeader_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2)
        {
            return;
        }

        _collectionsSortDescending = !_collectionsSortDescending;

        SortNodes(_collections, _collectionsSortDescending);
    }

    private static void
    SortNodes(
        ObservableCollection<CollectionNode> nodes,
        bool descending)
    {
        var byFavorite = nodes.OrderByDescending(n => n.IsFavorite);

        var sorted =
            (descending
                ? byFavorite.ThenByDescending(n => n.Name, StringComparer.OrdinalIgnoreCase)
                : byFavorite.ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase))
            .ToList();

        nodes.Clear();

        foreach (var node in sorted)
        {
            nodes.Add(node);

            SortNodes(node.Children, descending);
        }
    }

    private void
    RebuildFavoritesFolders()
    {
        foreach (var root in _collections)
        {
            if (root.Children.Count > 0
                && root.Children[0].IsFavoritesFolder)
            {
                root.Children.RemoveAt(0);
            }

            var favorites =
                CollectFavorites(root)
                    .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

            if (favorites.Count == 0)
            {
                continue;
            }

            var favoritesFolder =
                new CollectionNode
                {
                    Name = "Favorites",
                    IsRequest = false,
                    IsFavorite = true,
                    IsFavoritesFolder = true
                };

            foreach (var favorite in favorites)
            {
                favoritesFolder.Children.Add(favorite);
            }

            root.Children.Insert(0, favoritesFolder);
        }
    }

    private static IEnumerable<CollectionNode>
    CollectFavorites(
        CollectionNode node)
    {
        foreach (var child in node.Children)
        {
            if (child.IsFavoritesFolder)
            {
                continue;
            }

            if (child.IsRequest && child.IsFavorite)
            {
                yield return child;
            }

            foreach (var nested in CollectFavorites(child))
            {
                yield return nested;
            }
        }
    }

    private void
    SyncParamsFromUrl()
    {
        if (_syncingUrlAndParams)
        {
            return;
        }

        _syncingUrlAndParams = true;

        try
        {
            _params.Clear();

            var url = UrlTextBox.Text;
            var queryIndex = url.IndexOf('?');

            if (queryIndex < 0 || queryIndex == url.Length - 1)
            {
                return;
            }

            foreach (var pair in url[(queryIndex + 1)..]
                         .Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=', 2);

                _params.Add(
                    new HeaderItem
                    {
                        Enabled = true,
                        Key = Uri.UnescapeDataString(parts[0]),
                        Value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : ""
                    });
            }
        }
        finally
        {
            _syncingUrlAndParams = false;
        }
    }

    // Postman's ":name" path segments -- a separate mechanism from
    // {{var}} variables, with its own per-request value (not tied to any
    // environment). Unlike Params, this is one-directional (URL text ->
    // grid): the grid only lets the user fill in a value, never add or
    // remove a row, since the set of names comes straight from the URL.
    private static readonly Regex PathVariableNamePattern =
        new(@"(?<=/):(\w+)", RegexOptions.Compiled);

    private void
    SyncPathVariablesFromUrl()
    {
        var url = UrlTextBox.Text;
        var queryIndex = url.IndexOf('?');
        var pathPart = queryIndex >= 0 ? url[..queryIndex] : url;

        var names =
            PathVariableNamePattern.Matches(pathPart)
                .Select(m => m.Groups[1].Value)
                .Distinct()
                .ToList();

        for (var i = _pathVariables.Count - 1; i >= 0; i--)
        {
            if (!names.Contains(_pathVariables[i].Key))
            {
                _pathVariables.RemoveAt(i);
            }
        }

        foreach (var name in names)
        {
            if (!_pathVariables.Any(p => p.Key == name))
            {
                _pathVariables.Add(new HeaderItem { Key = name, Value = "" });
            }
        }

        PathVariablesButton.Visibility =
            _pathVariables.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_pathVariables.Count == 0)
        {
            PathVariablesPopup.IsOpen = false;
        }
    }

    private void
    PathVariablesButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        PathVariablesPopup.IsOpen = !PathVariablesPopup.IsOpen;
    }

    // PathVariablesButton sits near the tab row's right edge, so a plain
    // "Bottom" placement (left-edge-aligned under the button) pushed this
    // popup's right side straight off the window. Right-align it under
    // the button instead, once its content has actually been measured
    // (ActualWidth is still 0 before Opened fires).
    private void
    PathVariablesPopup_Opened(
        object sender,
        EventArgs e)
    {
        PathVariablesPopup.HorizontalOffset =
            PathVariablesButton.ActualWidth - PathVariablesPopupContent.ActualWidth;
    }

    private void
    SettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = !SettingsPopup.IsOpen;
    }

    // Right-aligns under the button for the same reason as
    // PathVariablesPopup_Opened above -- SettingsButton also sits near
    // the toolbar's right edge. (The popup originally also hosted a live
    // "Environment Variables" grid here; a DataGrid inside a Popup with
    // many rows measured/rendered wrong and overlapped, so that grid was
    // dropped in favor of the existing EnvironmentEditorWindow, opened
    // via the "Edit Environment Variables" item below instead.)
    private void
    SettingsPopup_Opened(
        object sender,
        EventArgs e)
    {
        SettingsPopup.HorizontalOffset =
            SettingsButton.ActualWidth - SettingsPopupContent.ActualWidth;
    }

    private void
    SyncUrlFromParams()
    {
        if (_syncingUrlAndParams)
        {
            return;
        }

        _syncingUrlAndParams = true;

        try
        {
            var baseUrl = UrlTextBox.Text.Split('?')[0];

            var enabledParams =
                _params
                    .Where(p => p.Enabled && !string.IsNullOrWhiteSpace(p.Key))
                    .ToList();

            UrlTextBox.Text =
                enabledParams.Count == 0
                    ? baseUrl
                    : $"{baseUrl}?{string.Join(
                        "&",
                        enabledParams.Select(p =>
                            $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value ?? "")}"))}";
        }
        finally
        {
            _syncingUrlAndParams = false;
        }
    }

    private void
    ParamsGrid_LostFocus(
        object sender,
        RoutedEventArgs e)
    {
        SyncUrlFromParams();
    }

    // Called by MainWindow after a global config import (ConfigExportWindow)
    // writes new collection/environment files straight to disk -- this
    // view's own tree was already loaded once at construction and never
    // watches the folder, so without this a colleague importing fresh
    // wouldn't see anything new until restarting the app.
    public void
    ReloadAfterExternalImport() =>
        LoadCollectionsAndEnvironments();

    private void
    LoadCollectionsAndEnvironments(
        string? reselectEnvironmentName = null)
    {
        reselectEnvironmentName ??=
            (EnvironmentCombo.SelectedItem as EnvironmentSet)?.Name;

        try
        {
            _collections.Clear();

            foreach (var root in _collectionStorage.LoadCollections())
            {
                _collections.Add(root);
            }

            _collectionsSortDescending = false;
            SortNodes(_collections, _collectionsSortDescending);
            RebuildFavoritesFolders();

            var environments =
                new List<EnvironmentSet>
                {
                    new() { Name = "(No Environment)" }
                };

            environments.AddRange(
                _collectionStorage.LoadEnvironments());

            EnvironmentCombo.ItemsSource = environments;

            var toReselect =
                reselectEnvironmentName != null
                    ? environments.FirstOrDefault(env =>
                        env.Name == reselectEnvironmentName)
                    : null;

            EnvironmentCombo.SelectedItem = toReselect ?? environments[0];

            UpdateGetTokenButtonState();

            if (_collectionStorage.LastCollectionLoadErrors.Count > 0)
            {
                Logger.Error(
                    "ApiClientView: couldn't read "
                    + $"{_collectionStorage.LastCollectionLoadErrors.Count} collection file(s): "
                    + string.Join("; ", _collectionStorage.LastCollectionLoadErrors));

                AppMessageBox.Show(
                    "Couldn't read:\n\n" + string.Join("\n", _collectionStorage.LastCollectionLoadErrors)
                    + "\n\nNot valid Postman Collection v2.1 JSON -- check the file and reload.",
                    "Collections loading error");
            }

            if (_collectionStorage.LastDuplicateCollectionWarnings.Count > 0)
            {
                Logger.Error(
                    "ApiClientView: duplicate collection name(s): "
                    + string.Join("; ", _collectionStorage.LastDuplicateCollectionWarnings));

                AppMessageBox.Show(
                    "Two or more collection files share the same name -- they show up as separate, "
                    + "identical-looking entries in the tree (the file name is now shown next to each "
                    + "to tell them apart), and a change made on one -- default headers, auth -- won't "
                    + "apply to the other. This is often a sync tool's conflict copy.\n\n"
                    + string.Join("\n", _collectionStorage.LastDuplicateCollectionWarnings)
                    + "\n\nCheck the Collections folder and remove or merge the duplicate.",
                    "Duplicate collection name",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            if (_collectionStorage.LastEnvironmentLoadErrors.Count > 0)
            {
                Logger.Error(
                    "ApiClientView: couldn't read "
                    + $"{_collectionStorage.LastEnvironmentLoadErrors.Count} environment file(s): "
                    + string.Join("; ", _collectionStorage.LastEnvironmentLoadErrors));

                AppMessageBox.Show(
                    "Couldn't read:\n\n" + string.Join("\n", _collectionStorage.LastEnvironmentLoadErrors)
                    + "\n\nNot valid Postman Environment JSON -- check the file and reload.",
                    "Environments loading error");
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ApiClientView: failed to load collections/environments.", ex);

            AppMessageBox.Show(
                ex.Message,
                "Collections loading error");
        }
    }

    private void
    EnvironmentCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        _collectionStorage.SaveLastEnvironmentName(
            (EnvironmentCombo.SelectedItem as EnvironmentSet)?.Name);

        UpdateGetTokenButtonState();
    }

    private void
    ReloadCollections_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        LoadCollectionsAndEnvironments();
    }

    // Opens the actual Collections\ subfolder LoadCollections() scans --
    // not RootFolder (its parent, which also holds Environments\): a
    // .json file dropped one level too high because this opened the
    // parent instead used to silently never show up, with no feedback
    // that it had landed in the wrong place at all. Environments\ already
    // has its own direct-opening button (AddEnvironment_Click).
    private void
    OpenCollectionsFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        _collectionStorage.EnsureFoldersExist();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = CollectionStorageService.CollectionsFolder,
                UseShellExecute = true
            });
    }

    private void
    NewEnvironment_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        var existingEnvironments = _collectionStorage.LoadEnvironments();

        var window =
            new NewEnvironmentWindow(_collectionStorage, existingEnvironments)
            {
                Owner = Window.GetWindow(this)
            };

        if (window.ShowDialog() == true && window.CreatedEnvironment != null)
        {
            LoadCollectionsAndEnvironments(window.CreatedEnvironment.Name);
        }
    }

    private void
    GeneratePerProfileEnvironments_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        var existingEnvironments = _collectionStorage.LoadEnvironments();

        if (existingEnvironments.Count == 0)
        {
            AppMessageBox.Show(
                "Create an environment first -- its variables are the template "
                + "each per-profile copy starts from.",
                "Generate per profile");

            return;
        }

        var window =
            new GenerateEnvironmentsPerProfileWindow(_collectionStorage, existingEnvironments)
            {
                Owner = Window.GetWindow(this)
            };

        if (window.ShowDialog() == true && window.CreatedOrUpdatedEnvironments.Count > 0)
        {
            LoadCollectionsAndEnvironments(window.CreatedOrUpdatedEnvironments[0].Name);
        }
    }

    private void
    AddEnvironment_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        _collectionStorage.EnsureFoldersExist();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = CollectionStorageService.EnvironmentsFolder,
                UseShellExecute = true
            });
    }

    private void
    OpenValueLabels_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        _collectionStorage.LoadValueLabels();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = CollectionStorageService.ValueLabelsFile,
                UseShellExecute = true
            });
    }

    private void
    ReloadEnvironments_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        LoadCollectionsAndEnvironments();
    }

    private void
    EditEnvironment_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        if (EnvironmentCombo.SelectedItem is not EnvironmentSet environment
            || string.IsNullOrEmpty(environment.FilePath))
        {
            AppMessageBox.Show(
                "Select an environment first (or add one via \"+\").",
                "No environment selected");

            return;
        }

        var editor =
            new EnvironmentEditorWindow(
                _collectionStorage,
                environment,
                CollectionVariableScanner.FindReferencedVariables(_collections));

        editor.Owner = Window.GetWindow(this);

        editor.ShowDialog();

        if (editor.Saved)
        {
            LoadCollectionsAndEnvironments(environment.Name);
        }
    }

    private void
    CollectionsTreeView_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode node
            || !node.IsRequest)
        {
            return;
        }

        _currentRequestNode = node;

        _selectedMethod =
            KnownHttpMethods.FirstOrDefault(m =>
                string.Equals(m, node.Method, StringComparison.OrdinalIgnoreCase))
            ?? "GET";

        UpdateMethodButtonAppearance();

        UrlTextBox.Text = node.Url;

        // UrlTextBox's TextChanged already re-detected the :name segments
        // (with blank values) via SyncPathVariablesFromUrl -- fill in the
        // values saved for this node.
        foreach (var pathVariable in node.PathVariables)
        {
            var row = _pathVariables.FirstOrDefault(p => p.Key == pathVariable.Key);

            if (row != null)
            {
                row.Value = pathVariable.Value;
            }
        }

        _headers.Clear();

        foreach (var header in node.Headers)
        {
            _headers.Add(header);
        }

        BodyTextBox.Text = node.Body;

        _bodyFormData.Clear();
        _bodyUrlEncoded.Clear();
        _binaryFilePath = null;
        BinaryFilePathText.Text = "No file selected";
        GraphQlQueryTextBox.Text = "";
        GraphQlVariablesTextBox.Text = "";

        switch (node.BodyMode)
        {
            case "none":
                BodyNoneRadio.IsChecked = true;
                break;

            case "formdata":
                foreach (var field in node.BodyFormData) _bodyFormData.Add(field);
                BodyFormDataRadio.IsChecked = true;
                break;

            case "urlencoded":
                foreach (var field in node.BodyFormData) _bodyUrlEncoded.Add(field);
                BodyUrlEncodedRadio.IsChecked = true;
                break;

            default:
                BodyRawRadio.IsChecked = true;
                break;
        }

        BearerTokenTextBox.Text = node.Auth.BearerToken;
        BasicUsernameTextBox.Text = node.Auth.Username;
        BasicPasswordBox.Password = node.Auth.Password;
        ApiKeyNameTextBox.Text = string.IsNullOrEmpty(node.Auth.ApiKeyName) ? "X-API-Key" : node.Auth.ApiKeyName;
        ApiKeyValueTextBox.Text = node.Auth.ApiKeyValue;

        _extractions.Clear();

        foreach (var extraction in node.PostResponseExtractions)
        {
            _extractions.Add(extraction);
        }

        AuthTypeCombo.SelectedIndex = node.Auth.Type switch
        {
            AuthType.None => 1,
            AuthType.Bearer => 2,
            AuthType.Basic => 3,
            AuthType.ApiKey => 4,
            _ => 0
        };

        RefreshAutoHeaders();
    }

    private void
    CollectionsTreeView_PreviewMouseRightButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (DataGridSortHelper.FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject)
            is { } item)
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    // Row-hover "Rename" icon: selects the row's TreeViewItem (Rename
    // reads CollectionsTreeView.SelectedItem, same as the context menu
    // path) then delegates to the exact same handler.
    private void
    TreeRowRename_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not DependencyObject fe
            || DataGridSortHelper.FindAncestor<TreeViewItem>(fe) is not { } item)
        {
            return;
        }

        item.IsSelected = true;
        item.Focus();

        RenameNode_Click(sender, e);
    }

    // Row-hover "more actions" icon: same select-then-open-menu sequence
    // as a real right-click, just triggered from a visible button instead
    // of requiring the user to already know to right-click.
    private void
    TreeRowMoreActions_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe
            || DataGridSortHelper.FindAncestor<TreeViewItem>(fe) is not { } item)
        {
            return;
        }

        item.IsSelected = true;
        item.Focus();

        if (CollectionsTreeView.ContextMenu is not { } menu)
        {
            return;
        }

        menu.PlacementTarget = fe;
        menu.IsOpen = true;
    }

    private List<CollectionNode> _requestSearchMatches = new();
    private int _requestSearchMatchIndex = -1;

    private void
    RequestSearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e) =>
        RunRequestSearch();

    private void
    RequestSearchBox_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:

                MoveToRequestMatch(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                e.Handled = true;

                break;

            case Key.Escape:

                RequestSearchBox.Text = "";
                e.Handled = true;

                break;
        }
    }

    private void
    RunRequestSearch()
    {
        var query = RequestSearchBox.Text?.Trim() ?? "";

        _requestSearchMatches.Clear();
        _requestSearchMatchIndex = -1;

        if (string.IsNullOrEmpty(query))
        {
            RequestSearchCountText.Visibility = Visibility.Collapsed;

            return;
        }

        _requestSearchMatches =
            _collections
                .SelectMany(EnumerateRequestNodes)
                .Where(n => n.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();

        _requestSearchMatchIndex = _requestSearchMatches.Count > 0 ? 0 : -1;

        RequestSearchCountText.Visibility = Visibility.Visible;
        UpdateRequestSearchCountText();

        if (_requestSearchMatchIndex >= 0)
        {
            ExpandAndSelectTreeNode(_requestSearchMatches[_requestSearchMatchIndex]);
        }
    }

    private static IEnumerable<CollectionNode>
    EnumerateRequestNodes(
        CollectionNode node)
    {
        if (node.IsRequest)
        {
            yield return node;
        }

        foreach (var child in node.Children)
        {
            foreach (var descendant in EnumerateRequestNodes(child))
            {
                yield return descendant;
            }
        }
    }

    private void
    MoveToRequestMatch(
        int direction)
    {
        if (_requestSearchMatches.Count == 0)
        {
            return;
        }

        _requestSearchMatchIndex =
            (_requestSearchMatchIndex + direction + _requestSearchMatches.Count)
            % _requestSearchMatches.Count;

        UpdateRequestSearchCountText();
        ExpandAndSelectTreeNode(_requestSearchMatches[_requestSearchMatchIndex]);
    }

    private void
    UpdateRequestSearchCountText()
    {
        RequestSearchCountText.Text =
            _requestSearchMatches.Count == 0
                ? "0/0"
                : $"{_requestSearchMatchIndex + 1}/{_requestSearchMatches.Count}";
    }

    // Folds every currently-expanded folder back up -- handy after a
    // search (or AddRequest/AddFolder's own auto-expand-to-reveal) has
    // left a lot of the tree open. Only ever touches realized
    // TreeViewItem containers (i.e. folders that are actually expanded);
    // a folder that was never opened has no container and is already
    // collapsed, nothing to do there. Recurses into each item's children
    // before collapsing the item itself, since collapsing a parent first
    // can make its children's containers unreachable.
    private void
    CollapseAllCollections_Click(
        object sender,
        RoutedEventArgs e) =>
        CollapseAllTreeItems(CollectionsTreeView);

    private static void
    CollapseAllTreeItems(
        ItemsControl container)
    {
        foreach (var item in container.Items)
        {
            if (container.ItemContainerGenerator.ContainerFromItem(item) is not TreeViewItem treeViewItem)
            {
                continue;
            }

            CollapseAllTreeItems(treeViewItem);

            treeViewItem.IsExpanded = false;
        }
    }

    private void
    ExpandAndSelectTreeNode(
        CollectionNode node)
    {
        var ancestors = new List<CollectionNode>();
        var current = node.Parent;

        while (current != null)
        {
            ancestors.Insert(0, current);
            current = current.Parent;
        }

        ItemsControl container = CollectionsTreeView;

        foreach (var ancestor in ancestors)
        {
            container.UpdateLayout();

            if (container.ItemContainerGenerator.ContainerFromItem(ancestor)
                is not TreeViewItem ancestorItem)
            {
                return;
            }

            ancestorItem.IsExpanded = true;

            container = ancestorItem;
        }

        container.UpdateLayout();

        if (container.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem targetItem)
        {
            return;
        }

        targetItem.IsSelected = true;

        targetItem.Dispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() => targetItem.BringIntoView()));
    }

    private void
    CollectionsContextMenu_Opened(
        object sender,
        RoutedEventArgs e)
    {
        var node = CollectionsTreeView.SelectedItem as CollectionNode;
        var isRequest = node?.IsRequest == true;
        var isRealNode = node != null && node.IsFavoritesFolder != true;
        var isFolder = isRealNode && !isRequest;

        AddRequestMenuItem.IsEnabled = isFolder;
        AddFolderMenuItem.IsEnabled = isFolder;
        UpdateRequestMenuItem.IsEnabled = isRequest;
        RenameMenuItem.IsEnabled = isRealNode;
        DeleteMenuItem.IsEnabled = isRealNode;

        FavoriteMenuItem.IsEnabled = isRequest;
        FavoriteMenuItem.Header =
            node?.IsFavorite == true
                ? "★ Remove from favorites"
                : "☆ Add to favorites";

        FolderAuthMenuItem.IsEnabled = isFolder;
        ApplyBearerToAllMenuItem.IsEnabled = isFolder;
    }

    private void
    ToggleFavorite_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode node
            || !node.IsRequest)
        {
            return;
        }

        node.IsFavorite = !node.IsFavorite;

        SortNodes(_collections, _collectionsSortDescending);
        RebuildFavoritesFolders();

        SaveCollectionOf(node);
    }

    private void
    EditFolderAuth_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode node
            || node.IsRequest)
        {
            return;
        }

        var editor =
            new FolderAuthWindow(node)
            {
                Owner = Window.GetWindow(this)
            };

        editor.ShowDialog();

        if (editor.Saved)
        {
            SaveCollectionOf(node);
            RefreshAutoHeaders();
        }
    }

    private void
    ApplyBearerTokenToAllRequests_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode target
            || target.IsRequest)
        {
            return;
        }

        var token =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "Bearer Token for all requests",
                "Token (an environment {{...}} variable is allowed):",
                "{{TMP_AUTH_Service_IdToken}}");

        if (token == null)
        {
            return;
        }

        var count = ApplyBearerTokenRecursive(target, token);

        SaveCollectionOf(target);
        RefreshAutoHeaders();

        AppMessageBox.Show(
            $"{count} request(s) updated under \"{target.Name}\".",
            "Bearer Token applied");
    }

    private static int
    ApplyBearerTokenRecursive(
        CollectionNode node,
        string token)
    {
        var count = 0;

        foreach (var child in node.Children)
        {
            if (child.IsFavoritesFolder)
            {
                continue;
            }

            if (child.IsRequest)
            {
                child.Auth = new AuthConfig { Type = AuthType.Bearer, BearerToken = token };
                count++;
            }
            else
            {
                count += ApplyBearerTokenRecursive(child, token);
            }
        }

        return count;
    }

    private void
    NewCollection_Click(
        object sender,
        RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;

        var name =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "New collection",
                "Collection name:",
                "My collection");

        if (name == null)
        {
            return;
        }

        try
        {
            _collectionStorage.CreateCollection(name);
            LoadCollectionsAndEnvironments();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.Message, "Collection creation error");
        }
    }

    private void
    AddFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode target
            || target.IsRequest)
        {
            return;
        }

        var name =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "New folder",
                "Folder name:",
                "New folder");

        if (name == null)
        {
            return;
        }

        target.Children.Add(
            new CollectionNode { Name = name, IsRequest = false, Parent = target });

        SaveCollectionOf(target);
    }

    private void
    AddRequestToCollection_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode target
            || target.IsRequest)
        {
            return;
        }

        var name =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "New request",
                "Request name:",
                "New request");

        if (name == null)
        {
            return;
        }

        HeadersGrid.CommitEdit(DataGridEditingUnit.Row, true);
        ParamsGrid.CommitEdit(DataGridEditingUnit.Row, true);
        BodyFormGrid.CommitEdit(DataGridEditingUnit.Row, true);
        PathVariablesGrid.CommitEdit(DataGridEditingUnit.Row, true);
        SyncUrlFromParams();

        var mode = GetSelectedBodyMode();

        var newNode =
            new CollectionNode
            {
                Name = name,
                IsRequest = true,
                Parent = target,
                Method = _selectedMethod,
                Url = UrlTextBox.Text.Trim(),

                Headers =
                    _headers
                        .Select(h => new HeaderItem { Enabled = h.Enabled, Key = h.Key, Value = h.Value })
                        .ToList(),

                Body = BodyTextBox.Text,
                BodyMode = mode,

                BodyFormData =
                    (mode == "urlencoded" ? _bodyUrlEncoded : _bodyFormData)
                        .Select(f => new HeaderItem { Enabled = f.Enabled, Key = f.Key, Value = f.Value })
                        .ToList(),

                Auth = BuildAuthConfig(),

                PostResponseExtractions =
                    _extractions
                        .Select(x => new HeaderItem { Enabled = x.Enabled, Key = x.Key, Value = x.Value })
                        .ToList(),

                PathVariables =
                    _pathVariables
                        .Select(p => new HeaderItem { Enabled = true, Key = p.Key, Value = p.Value })
                        .ToList()
            };

        target.Children.Add(newNode);

        _currentRequestNode = newNode;

        SaveCollectionOf(target);
    }

    private void
    UpdateRequestFromEditor_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode node
            || !node.IsRequest)
        {
            return;
        }

        HeadersGrid.CommitEdit(DataGridEditingUnit.Row, true);
        ParamsGrid.CommitEdit(DataGridEditingUnit.Row, true);
        BodyFormGrid.CommitEdit(DataGridEditingUnit.Row, true);
        PathVariablesGrid.CommitEdit(DataGridEditingUnit.Row, true);
        SyncUrlFromParams();

        var mode = GetSelectedBodyMode();

        node.Method = _selectedMethod;
        node.Url = UrlTextBox.Text.Trim();

        node.Headers =
            _headers
                .Select(h => new HeaderItem { Enabled = h.Enabled, Key = h.Key, Value = h.Value })
                .ToList();

        node.Body = BodyTextBox.Text;
        node.BodyMode = mode;

        node.BodyFormData =
            (mode == "urlencoded" ? _bodyUrlEncoded : _bodyFormData)
                .Select(f => new HeaderItem { Enabled = f.Enabled, Key = f.Key, Value = f.Value })
                .ToList();

        node.Auth = BuildAuthConfig();

        node.PostResponseExtractions =
            _extractions
                .Select(x => new HeaderItem { Enabled = x.Enabled, Key = x.Key, Value = x.Value })
                .ToList();

        node.PathVariables =
            _pathVariables
                .Select(p => new HeaderItem { Enabled = true, Key = p.Key, Value = p.Value })
                .ToList();

        RefreshNodeDisplay(node);
        RebuildFavoritesFolders();

        SaveCollectionOf(node);
    }

    private void
    ConfigureTokenRequest_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (EnvironmentCombo.SelectedItem is not EnvironmentSet environment
            || string.IsNullOrEmpty(environment.FilePath))
        {
            AppMessageBox.Show(
                "Select an environment first (or add one via \"+\").",
                "No environment selected");

            return;
        }

        var editor =
            new TokenRequestEditorWindow(
                _collectionStorage,
                environment,
                BuildSeedNodeFromEditor());

        editor.Owner = Window.GetWindow(this);

        editor.ShowDialog();

        if (editor.Saved)
        {
            _tokenExpiryUtc.Remove(environment.FilePath);

            UpdateGetTokenButtonState();
        }
    }

    // Lets "Configure Get Token" start from whatever request is currently
    // open in the main editor -- almost always the actual login/auth
    // request the user is looking right at when they reach for this --
    // instead of a blank form they'd have to retype URL/headers/body
    // into from scratch. Only used when the environment has no saved
    // token request yet (TokenRequestEditorWindow prefers that over this
    // seed).
    private CollectionNode
    BuildSeedNodeFromEditor()
    {
        HeadersGrid.CommitEdit(DataGridEditingUnit.Row, true);
        BodyFormGrid.CommitEdit(DataGridEditingUnit.Row, true);

        var mode = GetSelectedBodyMode();

        return new CollectionNode
        {
            Method = _selectedMethod,
            Url = UrlTextBox.Text.Trim(),

            Headers =
                _headers
                    .Select(h => new HeaderItem { Enabled = h.Enabled, Key = h.Key, Value = h.Value })
                    .ToList(),

            Body = BodyTextBox.Text,
            BodyMode = mode,

            BodyFormData =
                (mode == "urlencoded" ? _bodyUrlEncoded : _bodyFormData)
                    .Select(f => new HeaderItem { Enabled = f.Enabled, Key = f.Key, Value = f.Value })
                    .ToList(),

            Auth = BuildAuthConfig()
        };
    }

    private async void
    GetToken_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_getTokenCancellation != null)
        {
            _getTokenCancellation.Cancel();
            return;
        }

        if (EnvironmentCombo.SelectedItem is not EnvironmentSet environment)
        {
            AppMessageBox.Show(
                "Select an environment first.");

            return;
        }

        var node = environment.TokenRequestConfig;

        if (node == null)
        {
            AppMessageBox.Show(
                "No \"Get Token\" request configured for this environment yet. Click the gear icon "
                + "next to \"Get Token\" to configure it.",
                "Get Token not configured");

            return;
        }

        var auth =
            node.Auth.Type != AuthType.Inherit
                ? node.Auth
                : new AuthConfig { Type = AuthType.None };

        var requestBody =
            new RequestBody
            {
                Mode = node.BodyMode,
                Raw = node.Body,
                FormData = node.BodyMode == "formdata" ? node.BodyFormData.ToList() : new List<HeaderItem>(),
                UrlEncoded = node.BodyMode == "urlencoded" ? node.BodyFormData.ToList() : new List<HeaderItem>()
            };

        _getTokenCancellation = new CancellationTokenSource();

        var cancellationToken = _getTokenCancellation.Token;

        try
        {
            GetTokenButtonText.Text = "Cancel";
            GetTokenButton.ToolTip = "Cancel this request";

            Logger.Debug($"ApiClientView: Get Token -- sending {node.Method} {node.Url} for environment '{environment.Name}'.");

            var result =
                await _apiClientService.SendAsync(
                    node.Method,
                    node.Url,
                    node.Headers,
                    requestBody,
                    auth,
                    environment.ToSubstitutionMap(),
                    node.PathVariables,
                    cancellationToken);

            // Shown in the Response panel either way, success or failure --
            // a 401/403/etc. almost always carries the real reason in its
            // body (an invalid key, a missing scope...), which used to be
            // thrown away in favor of a bare "request failed" message box
            // that left nothing to actually debug with besides the status
            // code.
            StatusTextBlock.Text = result.StatusDisplay;
            StatusTextBlock.Foreground = result.StatusAccentBrush ?? (Brush)FindResource("TextSecondaryBrush");
            StatusDot.Fill = result.StatusAccentBrush ?? (Brush)FindResource("TextSecondaryBrush");
            StatusBadge.Background = result.StatusBackground ?? (Brush)FindResource("SurfaceAltBrush");
            StatusBadge.Visibility = Visibility.Visible;
            TimingTextBlock.Text = $"{result.ElapsedMs} ms • {result.Body.Length:N0} chars";

            ResponseHeadersTextBox.Text = result.Headers;

            LoadResponseBody(result.Body);

            if (result.StatusCode is < 200 or >= 300)
            {
                Logger.Info($"ApiClientView: Get Token -- request failed ({result.StatusDisplay}).");

                AppMessageBox.Show(
                    $"The token request failed ({result.StatusDisplay}). "
                    + "See the Response panel below for the server's own error message.",
                    "Get Token failed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            var rules =
                node.PostResponseExtractions
                    .Where(r => r.Enabled
                        && !string.IsNullOrWhiteSpace(r.Key)
                        && !string.IsNullOrWhiteSpace(r.Value))
                    .ToList();

            ApplyExtractionRules(rules, environment, result.Body);

            _tokenExpiryUtc[environment.FilePath] = ParseExpiryUtc(result.Body);

            Logger.Info(
                $"ApiClientView: Get Token -- succeeded for environment '{environment.Name}', "
                + $"expiry={_tokenExpiryUtc[environment.FilePath]?.ToString("O") ?? "(unknown)"}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Logger.Debug($"ApiClientView: Get Token -- cancelled by user for environment '{environment.Name}'.");
        }
        catch (OperationCanceledException)
        {
            Logger.Info($"ApiClientView: Get Token -- timed out for environment '{environment.Name}'.");

            AppMessageBox.Show(
                "The server didn't respond within 100 seconds, so the request was aborted. "
                + "Check the URL, your network, and that the server is actually reachable.",
                "Get Token timed out",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            Logger.Error("ApiClientView: Get Token request failed.", ex);

            AppMessageBox.Show(ex.Message, "Get Token error");
        }
        finally
        {
            _getTokenCancellation = null;

            GetTokenButtonText.Text = "Get Token";

            UpdateGetTokenButtonState();
        }
    }

    private void
    UpdateGetTokenButtonState()
    {
        if (GetTokenButton == null)
        {
            return;
        }

        if (EnvironmentCombo.SelectedItem is not EnvironmentSet environment
            || environment.TokenRequestConfig == null)
        {
            GetTokenButton.ClearValue(BackgroundProperty);
            GetTokenButton.ClearValue(BorderBrushProperty);
            GetTokenButton.ClearValue(ForegroundProperty);
            GetTokenButton.ToolTip =
                "No \"Get Token\" request configured for this environment yet "
                + "(click the gear icon to configure one).";

            return;
        }

        var expiry = _tokenExpiryUtc.GetValueOrDefault(environment.FilePath);
        var isValid = expiry.HasValue && expiry.Value > DateTime.UtcNow;

        if (isValid)
        {
            GetTokenButton.Background = (Brush)FindResource("SuccessSoftBrush");
            GetTokenButton.BorderBrush = (Brush)FindResource("SuccessBrush");
            GetTokenButton.Foreground = (Brush)FindResource("SuccessBrush");
            GetTokenButton.ToolTip =
                $"Token valid until {expiry!.Value.ToLocalTime():HH:mm:ss} -- click to fetch a new one anyway.";
        }
        else
        {
            GetTokenButton.Background = (Brush)FindResource("DangerSoftBrush");
            GetTokenButton.BorderBrush = (Brush)FindResource("DangerBrush");
            GetTokenButton.Foreground = (Brush)FindResource("DangerBrush");
            GetTokenButton.ToolTip =
                expiry.HasValue
                    ? "Token expired -- click to fetch a new one."
                    : "Token not fetched yet, or its expiry could not be determined from the response "
                        + "-- click to fetch.";
        }
    }

    // Looks for an expires_in/expiresIn field (case-insensitive, number or
    // numeric string, in seconds) anywhere in a token response, per the
    // OAuth2 client-credentials convention -- not just at the top level,
    // since a real response is just as likely to wrap the token fields in
    // an envelope (e.g. {"Data": {"accessToken": ..., "expiresIn": ...}}).
    // Returns null if absent/unparsable.
    private static DateTime?
    ParseExpiryUtc(
        string responseBody)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBody);

            var seconds = FindExpirySeconds(document.RootElement);

            if (seconds.HasValue)
            {
                return DateTime.UtcNow.AddSeconds(seconds.Value);
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static double?
    FindExpirySeconds(
        JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:

                foreach (var property in element.EnumerateObject())
                {
                    if (string.Equals(property.Name, "expires_in", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(property.Name, "expiresIn", StringComparison.OrdinalIgnoreCase))
                    {
                        var seconds =
                            property.Value.ValueKind switch
                            {
                                JsonValueKind.Number => property.Value.GetDouble(),
                                JsonValueKind.String when double.TryParse(property.Value.GetString(), out var parsed) => parsed,
                                _ => (double?)null
                            };

                        if (seconds.HasValue)
                        {
                            return seconds;
                        }
                    }
                }

                foreach (var property in element.EnumerateObject())
                {
                    var nested = FindExpirySeconds(property.Value);

                    if (nested.HasValue)
                    {
                        return nested;
                    }
                }

                return null;

            case JsonValueKind.Array:

                foreach (var item in element.EnumerateArray())
                {
                    var nested = FindExpirySeconds(item);

                    if (nested.HasValue)
                    {
                        return nested;
                    }
                }

                return null;

            default:

                return null;
        }
    }

    private void
    RenameNode_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode node)
        {
            return;
        }

        var name =
            TextInputWindow.Prompt(
                Window.GetWindow(this),
                "Rename",
                "New name:",
                node.Name);

        if (name == null)
        {
            return;
        }

        node.Name = name;

        RefreshNodeDisplay(node);
        RebuildFavoritesFolders();

        SaveCollectionOf(node);
    }

    private void
    DeleteNode_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CollectionsTreeView.SelectedItem is not CollectionNode node)
        {
            return;
        }

        if (node.Parent == null)
        {
            if (AppMessageBox.Show(
                    $"Permanently delete the collection \"{node.Name}\" (including its file)?",
                    "Delete collection",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning)
                != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                _collectionStorage.DeleteCollectionFile(node.FilePath ?? "");
            }
            catch (Exception ex)
            {
                AppMessageBox.Show(ex.Message, "Delete error");
                return;
            }

            _collections.Remove(node);
            return;
        }

        if (AppMessageBox.Show(
                $"Delete \"{node.Name}\"?",
                "Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning)
            != MessageBoxResult.Yes)
        {
            return;
        }

        var parent = node.Parent;

        // Snapshotted before the removal is actually saved -- once a
        // collection lives in a folder several colleagues can write to,
        // deleting a folder/request here still overwrites that one
        // shared file, so it gets the same "recoverable in Backup"
        // treatment as a whole-collection delete.
        BackupHelper.SnapshotBeforeDelete(parent.GetRoot().FilePath ?? "");

        parent.Children.Remove(node);
        RebuildFavoritesFolders();

        SaveCollectionOf(parent);
    }

    private void
    RefreshNodeDisplay(
        CollectionNode node)
    {
        var siblings = node.Parent?.Children ?? _collections;
        var index = siblings.IndexOf(node);

        if (index < 0)
        {
            return;
        }

        siblings.RemoveAt(index);
        siblings.Insert(index, node);
    }

    private void
    SaveCollectionOf(
        CollectionNode node)
    {
        try
        {
            _collectionStorage.SaveCollection(node.GetRoot());
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.Message, "Collection save error");
        }
    }

    private void
    AuthTypeCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (BearerAuthPanel == null
            || BasicAuthPanel == null
            || ApiKeyAuthPanel == null)
        {
            return;
        }

        BearerAuthPanel.Visibility = Visibility.Collapsed;
        BasicAuthPanel.Visibility = Visibility.Collapsed;
        ApiKeyAuthPanel.Visibility = Visibility.Collapsed;

        switch (AuthTypeCombo.SelectedIndex)
        {
            case 2:
                BearerAuthPanel.Visibility = Visibility.Visible;
                break;

            case 3:
                BasicAuthPanel.Visibility = Visibility.Visible;
                break;

            case 4:
                ApiKeyAuthPanel.Visibility = Visibility.Visible;
                break;
        }

        RefreshAutoHeaders();
    }

    // Not a path variable (those get their own dedicated popup) -- a
    // plain {{var}} that's read from the environment everywhere else
    // too, but some of these are really per-test scratch values (a
    // customer/card number) that change on every run, where opening the
    // full environment editor just to flip one value is the friction
    // being removed here.
    private static readonly Regex QuickVariablePattern =
        new(@"\{\{(\w+)\}\}", RegexOptions.Compiled);

    private string? _quickEditVariableName;

    private static string?
    FindVariableNameAt(
        string text,
        int index)
    {
        foreach (Match match in QuickVariablePattern.Matches(text))
        {
            if (index >= match.Index && index <= match.Index + match.Length)
            {
                return match.Groups[1].Value;
            }
        }

        return null;
    }

    // Belt-and-suspenders for QuickVariablePopup's click-outside-to-close,
    // independent of StaysOpen="False"'s own dismiss logic. This handler
    // does fire for clicks on the popup's own content (Apply/Cancel/the
    // TextBox) -- Popup.Child stays reachable from here -- so it must
    // check ancestry and only close on a click that's genuinely outside;
    // closing unconditionally here was swallowing clicks on Apply/Cancel
    // before their own Click handler ever ran.
    private void
    ApiClientView_PreviewMouseDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (QuickVariablePopup.IsOpen
            && e.OriginalSource is DependencyObject source
            && !IsDescendantOf(source, QuickVariablePopup.Child))
        {
            QuickVariablePopup.IsOpen = false;
        }
    }

    private static bool
    IsDescendantOf(
        DependencyObject? element,
        DependencyObject? ancestor)
    {
        while (element != null)
        {
            if (element == ancestor)
            {
                return true;
            }

            element =
                element is Visual
                    ? VisualTreeHelper.GetParent(element)
                    : LogicalTreeHelper.GetParent(element);
        }

        return false;
    }

    private void
    UrlTextBox_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        var charIndex =
            UrlTextBox.GetCharacterIndexFromPoint(
                e.GetPosition(UrlTextBox),
                true);

        if (charIndex < 0)
        {
            return;
        }

        var varName = FindVariableNameAt(UrlTextBox.Text, charIndex);

        if (varName == null)
        {
            // Not over a {{var}} token -- leave the default double-click
            // word-selection behavior alone.
            return;
        }

        _quickEditVariableName = varName;

        var existingValue =
            (EnvironmentCombo.SelectedItem as EnvironmentSet)?
                .Variables
                .FirstOrDefault(v => v.Key == varName)?
                .Value;

        QuickVariableNameText.Text = $"Variable: {varName}";
        QuickVariableValueTextBox.Text = existingValue ?? "";

        QuickVariablePopup.IsOpen = true;

        // Focusing the TextBox in the same call that opens the popup races
        // with StaysOpen="False"'s own outside-click capture setup -- the
        // capture ends up on the wrong element and clicking outside never
        // closes the popup. Deferring to the next dispatcher cycle lets the
        // popup finish opening (and arm its light-dismiss capture) first.
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                QuickVariableValueTextBox.Focus();
                QuickVariableValueTextBox.SelectAll();
            }));
    }

    private void
    QuickVariableValueTextBox_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyQuickVariableEdit();
        }
        else if (e.Key == Key.Escape)
        {
            QuickVariablePopup.IsOpen = false;
        }
    }

    private void
    QuickVariableApply_Click(
        object sender,
        RoutedEventArgs e)
    {
        ApplyQuickVariableEdit();
    }

    private void
    QuickVariableCancel_Click(
        object sender,
        RoutedEventArgs e)
    {
        QuickVariablePopup.IsOpen = false;
    }

    private void
    ApplyQuickVariableEdit()
    {
        if (_quickEditVariableName == null)
        {
            return;
        }

        if (EnvironmentCombo.SelectedItem is not EnvironmentSet environment
            || string.IsNullOrEmpty(environment.FilePath))
        {
            AppMessageBox.Show(
                "Select an environment first (or add one via \"+\").",
                "No environment selected");

            return;
        }

        var value = QuickVariableValueTextBox.Text;

        var existing =
            environment.Variables.FirstOrDefault(v => v.Key == _quickEditVariableName);

        if (existing != null)
        {
            existing.Enabled = true;
            existing.Value = value;
        }
        else
        {
            environment.Variables.Add(
                new HeaderItem { Enabled = true, Key = _quickEditVariableName, Value = value });
        }

        try
        {
            _collectionStorage.SaveEnvironment(environment);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.Message, "Save error");

            return;
        }

        QuickVariablePopup.IsOpen = false;

        RefreshAutoHeaders();
    }

    private async void
    UrlTextBox_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        await SendAsync();
    }

    private async void
    SendButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        // While a request is in flight the button turns into "Cancel" --
        // it used to just get disabled, leaving no way to give up on a
        // request that never responds short of waiting out the 100s
        // HttpClient timeout.
        if (_sendCancellation != null)
        {
            _sendCancellation.Cancel();
            return;
        }

        await SendAsync();
    }

    public async Task
    SendAsync()
    {
        if (_sendCancellation != null)
        {
            // Already in flight -- the button itself is the way to cancel
            // this one (see SendButton_Click); a second, unrelated trigger
            // (Enter key, double-clicking a request in the tree...) firing
            // meanwhile is ignored rather than silently restarting it.
            return;
        }

        var url = UrlTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(url))
        {
            AppMessageBox.Show(
                "Enter a URL");

            return;
        }

        var method = _selectedMethod;

        HeadersGrid.CommitEdit(DataGridEditingUnit.Row, true);
        ParamsGrid.CommitEdit(DataGridEditingUnit.Row, true);
        BodyFormGrid.CommitEdit(DataGridEditingUnit.Row, true);
        PathVariablesGrid.CommitEdit(DataGridEditingUnit.Row, true);
        SyncUrlFromParams();

        url = UrlTextBox.Text.Trim();

        _sendCancellation = new CancellationTokenSource();

        var cancellationToken = _sendCancellation.Token;

        try
        {
            StatusBadge.Visibility = Visibility.Collapsed;
            TimingTextBlock.Text = "";
            SendProgressBar.Visibility = Visibility.Visible;
            SendButtonText.Text = "Cancel";
            SendButton.ToolTip = "Cancel this request";

            var auth = ResolveAuthConfigForSend();

            var variables =
                (EnvironmentCombo.SelectedItem as EnvironmentSet)?.ToSubstitutionMap();

            Logger.Debug(
                $"ApiClientView: auth resolved for send -- type={auth.Type}, "
                + $"bearerToken='{MaskForLog(auth.BearerToken)}', "
                + $"available variables=[{string.Join(", ", (variables ?? new()).Select(kv => $"{kv.Key}({kv.Value.Length} chars)"))}].");

            var requestBody =
                new RequestBody
                {
                    Mode = GetSelectedBodyMode(),
                    Raw = BodyTextBox.Text,
                    RawContentType = GetRawContentType(),
                    FormData = _bodyFormData.ToList(),
                    UrlEncoded = _bodyUrlEncoded.ToList(),
                    BinaryFilePath = _binaryFilePath,
                    GraphQlQuery = GraphQlQueryTextBox.Text,
                    GraphQlVariables = GraphQlVariablesTextBox.Text
                };

            Logger.Debug($"ApiClientView: sending {method} {url}");

            var result =
                await _apiClientService.SendAsync(
                    method,
                    url,
                    ResolveHeadersForSend(),
                    requestBody,
                    auth,
                    variables,
                    _pathVariables.ToList(),
                    cancellationToken);

            Logger.Info($"ApiClientView: {method} {url} -> {result.StatusDisplay} ({result.ElapsedMs} ms)");

            StatusTextBlock.Text = result.StatusDisplay;
            StatusTextBlock.Foreground = result.StatusAccentBrush ?? (Brush)FindResource("TextSecondaryBrush");
            StatusDot.Fill = result.StatusAccentBrush ?? (Brush)FindResource("TextSecondaryBrush");
            StatusBadge.Background = result.StatusBackground ?? (Brush)FindResource("SurfaceAltBrush");
            StatusBadge.Visibility = Visibility.Visible;
            TimingTextBlock.Text = $"{result.ElapsedMs} ms • {result.Body.Length:N0} chars";

            ResponseHeadersTextBox.Text = result.Headers;

            LoadResponseBody(result.Body);

            if (result.StatusCode is >= 200 and < 300)
            {
                ApplyPostResponseExtractions(result.Body);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user clicked Cancel -- HttpClient's own 100s timeout
            // (below) cancels an internal token of its own, not this one,
            // so seeing *this* token cancelled means it was requested here.
            Logger.Debug($"ApiClientView: request {method} {url} cancelled by user.");

            StatusTextBlock.Text = "Cancelled";
            StatusTextBlock.Foreground = (Brush)FindResource("TextSecondaryBrush");
            StatusDot.Fill = (Brush)FindResource("TextSecondaryBrush");
            StatusBadge.Background = (Brush)FindResource("SurfaceAltBrush");
            StatusBadge.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException)
        {
            Logger.Info($"ApiClientView: request {method} {url} timed out.");

            AppMessageBox.Show(
                "The server didn't respond within 100 seconds, so the request was aborted. "
                + "Check the URL, your network, and that the server is actually reachable.",
                "Request timed out",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            Logger.Error($"ApiClientView: request {method} {url} failed.", ex);

            ResponseHeadersTextBox.Text = "";
            ResponseBodyEditor.Text = "";
            AppMessageBox.Show(
                ex.Message,
                "Request error");
        }
        finally
        {
            SendProgressBar.Visibility = Visibility.Collapsed;
            SendButtonText.Text = "Send";
            SendButton.ToolTip = null;
            _sendCancellation = null;
        }
    }

    private void
    LoadResponseBody(
        string body)
    {
        _lastResponseBody = body;

        ResponseBodyEditor.Text =
            JsonFormattingHelper.FormatJson(body);

        ResponseBodyEditor.TextArea
            .TextView
            .LineTransformers
            .Clear();

        ResponseBodyEditor.TextArea
            .TextView
            .LineTransformers
            .Add(new JsonFormattingHelper.JsonColorizer());

        ResponseBodyEditor.TextArea
            .TextView
            .Redraw();

        RefreshResponseView();
        UpdatePaginationControls();
        UpdateSizeSortControls();
    }

    private (HeaderItem Param, string Mode, int Step)?
    DetectPagination()
    {
        var offsetParam =
            _params.FirstOrDefault(p =>
                p.Enabled
                && string.Equals(p.Key?.Trim(), "offset", StringComparison.OrdinalIgnoreCase));

        if (offsetParam != null)
        {
            var step =
                TryGetIntParam("size")
                ?? TryGetIntParam("limit")
                ?? TryGetIntParam("pageSize")
                ?? TryGetResponseIntField("size")
                ?? TryGetResponseIntField("pageSize")
                ?? 20;

            return (offsetParam, "offset", step);
        }

        var pageKeys = new[] { "page", "pagenumber", "pageindex" };

        var pageParam =
            _params.FirstOrDefault(p =>
                p.Enabled
                && p.Key != null
                && pageKeys.Contains(p.Key.Trim().ToLowerInvariant()));

        return pageParam != null
            ? (pageParam, "page", 1)
            : null;
    }

    private int?
    TryGetIntParam(
        string key)
    {
        var param =
            _params.FirstOrDefault(p =>
                p.Enabled
                && string.Equals(p.Key?.Trim(), key, StringComparison.OrdinalIgnoreCase));

        return param != null && int.TryParse(param.Value, out var value)
            ? value
            : null;
    }

    private int?
    TryGetResponseIntField(
        string key)
    {
        if (string.IsNullOrWhiteSpace(_lastResponseBody))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(_lastResponseBody);

            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(key, out var element)
                && element.ValueKind == JsonValueKind.Number
                    ? element.GetInt32()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void
    UpdatePaginationControls()
    {
        var pagination = DetectPagination();

        if (pagination == null)
        {
            PrevPageButton.Visibility = Visibility.Collapsed;
            NextPageButton.Visibility = Visibility.Collapsed;
            PageInfoTextBlock.Visibility = Visibility.Collapsed;

            return;
        }

        var (param, mode, step) = pagination.Value;

        int.TryParse(param.Value, out var current);

        PrevPageButton.Visibility = Visibility.Visible;
        NextPageButton.Visibility = Visibility.Visible;
        PageInfoTextBlock.Visibility = Visibility.Visible;

        PrevPageButton.IsEnabled = current > 0;

        if (mode == "offset")
        {
            var total =
                TryGetResponseIntField("items")
                ?? TryGetResponseIntField("total")
                ?? TryGetResponseIntField("totalItems")
                ?? TryGetResponseIntField("count");

            NextPageButton.IsEnabled = !total.HasValue || current + step < total.Value;

            PageInfoTextBlock.Text =
                total.HasValue
                    ? $"offset {current} / {total.Value}"
                    : $"offset {current}";
        }
        else
        {
            var totalPages =
                TryGetResponseIntField("pages")
                ?? TryGetResponseIntField("totalPages");

            NextPageButton.IsEnabled = !totalPages.HasValue || current + 1 < totalPages.Value;

            PageInfoTextBlock.Text =
                totalPages.HasValue
                    ? $"page {current} / {totalPages.Value}"
                    : $"page {current}";
        }
    }

    private async void
    PrevPage_Click(
        object sender,
        RoutedEventArgs e) =>
        await GoToAdjacentPageAsync(-1);

    private async void
    NextPage_Click(
        object sender,
        RoutedEventArgs e) =>
        await GoToAdjacentPageAsync(1);

    private async Task
    GoToAdjacentPageAsync(
        int direction)
    {
        var pagination = DetectPagination();

        if (pagination == null)
        {
            return;
        }

        var (param, mode, step) = pagination.Value;

        int.TryParse(param.Value, out var current);

        var next =
            mode == "offset"
                ? current + direction * step
                : current + direction;

        if (next < 0)
        {
            next = 0;
        }

        param.Value = next.ToString();

        ParamsGrid.Items.Refresh();

        SyncUrlFromParams();

        await SendAsync();
    }

    private HeaderItem?
    DetectSizeParam()
    {
        var sizeKeys = new[] { "size", "limit", "pagesize" };

        return _params.FirstOrDefault(p =>
            p.Enabled
            && p.Key != null
            && sizeKeys.Contains(p.Key.Trim().ToLowerInvariant()));
    }

    private HeaderItem?
    DetectSortParam()
    {
        var sortKeys = new[] { "sort", "order", "direction", "sortdirection", "sortorder" };

        return _params.FirstOrDefault(p =>
            p.Enabled
            && p.Key != null
            && sortKeys.Contains(p.Key.Trim().ToLowerInvariant())
            && p.Value != null
            && (string.Equals(p.Value.Trim(), "asc", StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.Value.Trim(), "desc", StringComparison.OrdinalIgnoreCase)));
    }

    private void
    UpdateSizeSortControls()
    {
        var sizeParam = DetectSizeParam();

        PageSizeLabel.Visibility = sizeParam != null ? Visibility.Visible : Visibility.Collapsed;
        PageSizeBox.Visibility = sizeParam != null ? Visibility.Visible : Visibility.Collapsed;

        if (sizeParam != null)
        {
            PageSizeBox.Text = sizeParam.Value;
        }

        var sortParam = DetectSortParam();

        SortToggleButton.Visibility = sortParam != null ? Visibility.Visible : Visibility.Collapsed;

        if (sortParam != null)
        {
            var isDescending = string.Equals(sortParam.Value?.Trim(), "desc", StringComparison.OrdinalIgnoreCase);

            SortToggleButton.Content = isDescending ? "Sort ▼ Descending" : "Sort ▲ Ascending";
        }
    }

    private void
    ResetPageToStart()
    {
        var pagination = DetectPagination();

        if (pagination != null)
        {
            pagination.Value.Param.Value = "0";
        }
    }

    private async void
    PageSizeBox_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;

        await ApplyPageSizeAsync();
    }

    private async void
    PageSizeBox_LostFocus(
        object sender,
        RoutedEventArgs e) =>
        await ApplyPageSizeAsync();

    private async Task
    ApplyPageSizeAsync()
    {
        var sizeParam = DetectSizeParam();

        if (sizeParam == null)
        {
            return;
        }

        if (!int.TryParse(PageSizeBox.Text.Trim(), out var newSize)
            || newSize <= 0)
        {
            PageSizeBox.Text = sizeParam.Value;

            return;
        }

        if (sizeParam.Value == newSize.ToString())
        {
            return;
        }

        sizeParam.Value = newSize.ToString();

        ResetPageToStart();
        ParamsGrid.Items.Refresh();
        SyncUrlFromParams();

        await SendAsync();
    }

    private async void
    SortToggle_Click(
        object sender,
        RoutedEventArgs e)
    {
        var sortParam = DetectSortParam();

        if (sortParam == null)
        {
            return;
        }

        var isDescending = string.Equals(sortParam.Value?.Trim(), "desc", StringComparison.OrdinalIgnoreCase);

        sortParam.Value = isDescending ? "asc" : "desc";

        ResetPageToStart();
        ParamsGrid.Items.Refresh();
        SyncUrlFromParams();

        await SendAsync();
    }

    private void
    ResponseViewMode_Changed(
        object sender,
        RoutedEventArgs e) =>
        RefreshResponseView();

    private void
    RefreshResponseView()
    {
        if (ResponseBodyEditor == null
            || ResponsePrettyContainer == null
            || ResponsePrettyContent == null)
        {
            return;
        }

        if (ResponseViewRawRadio?.IsChecked == true)
        {
            ResponseBodyEditor.Visibility = Visibility.Visible;
            ResponsePrettyContainer.Visibility = Visibility.Collapsed;
        }
        else
        {
            ResponseBodyEditor.Visibility = Visibility.Collapsed;
            ResponsePrettyContainer.Visibility = Visibility.Visible;

            var valueLabels = _collectionStorage.LoadValueLabels();

            var hasValueLabelsError = _collectionStorage.LastValueLabelsError != null;

            ValueLabelsWarningText.Visibility =
                hasValueLabelsError ? Visibility.Visible : Visibility.Collapsed;

            ValueLabelsWarningText.ToolTip =
                hasValueLabelsError
                    ? $"Invalid ValueLabels.json, no labels applied: {_collectionStorage.LastValueLabelsError}"
                    : null;

            // Surfaced on the collapsed Settings button too (SettingsWarningDot)
            // -- Edit Value Labels now lives inside that popup, so without this
            // dot there'd be no at-a-glance sign anything needs attention.
            SettingsWarningDot.Visibility =
                hasValueLabelsError ? Visibility.Visible : Visibility.Collapsed;

            _lastCardsView = JsonCardViewBuilder.Build(_lastResponseBody, valueLabels);

            ResponsePrettyContent.Content =
                _lastCardsView?.Root
                ?? new TextBlock
                {
                    Text = "Non-JSON response: see the \"Raw\" view.",
                    FontStyle = FontStyles.Italic,
                    Foreground = (Brush)FindResource("TextMutedBrush"),
                    Margin = new Thickness(8)
                };
        }

        RunResponseSearch();
    }

    private JsonCardViewResult? _lastCardsView;
    private List<JsonCardSearchEntry> _cardSearchMatches = new();
    private readonly List<int> _rawSearchMatchOffsets = new();
    private int _searchMatchIndex = -1;
    private static readonly Brush SearchMatchBrush = CreateSearchMatchBrush();

    private static Brush
    CreateSearchMatchBrush()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xFF, 0xE9, 0x8A));
        brush.Freeze();

        return brush;
    }

    private void
    ResponseSearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e) =>
        RunResponseSearch();

    private void
    ResponseSearchBox_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:

                MoveToSearchMatch(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                e.Handled = true;

                break;

            case Key.Escape:

                ResponseSearchBox.Text = "";
                e.Handled = true;

                break;
        }
    }

    private void
    ResponseSearchPrev_Click(
        object sender,
        RoutedEventArgs e) =>
        MoveToSearchMatch(-1);

    private void
    ResponseSearchNext_Click(
        object sender,
        RoutedEventArgs e) =>
        MoveToSearchMatch(1);

    private void
    RunResponseSearch()
    {
        ClearSearchHighlight();

        var query = ResponseSearchBox.Text?.Trim() ?? "";

        _cardSearchMatches = new List<JsonCardSearchEntry>();
        _rawSearchMatchOffsets.Clear();
        _searchMatchIndex = -1;

        if (string.IsNullOrEmpty(query))
        {
            ResponseSearchCountText.Visibility = Visibility.Collapsed;
            ResponseSearchPrevButton.Visibility = Visibility.Collapsed;
            ResponseSearchNextButton.Visibility = Visibility.Collapsed;

            return;
        }

        var isRawMode = ResponseViewRawRadio?.IsChecked == true;

        if (isRawMode)
        {
            var text = ResponseBodyEditor.Text ?? "";
            var searchFrom = 0;

            while (true)
            {
                var found = text.IndexOf(query, searchFrom, StringComparison.OrdinalIgnoreCase);

                if (found < 0)
                {
                    break;
                }

                _rawSearchMatchOffsets.Add(found);
                searchFrom = found + Math.Max(query.Length, 1);
            }

            _searchMatchIndex = _rawSearchMatchOffsets.Count > 0 ? 0 : -1;
        }
        else
        {
            _cardSearchMatches =
                _lastCardsView?.SearchEntries
                    .Where(entry => entry.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToList()
                ?? new List<JsonCardSearchEntry>();

            _searchMatchIndex = _cardSearchMatches.Count > 0 ? 0 : -1;
        }

        var totalMatches = isRawMode ? _rawSearchMatchOffsets.Count : _cardSearchMatches.Count;

        ResponseSearchCountText.Visibility = Visibility.Visible;
        ResponseSearchPrevButton.Visibility = Visibility.Visible;
        ResponseSearchNextButton.Visibility = Visibility.Visible;
        ResponseSearchPrevButton.IsEnabled = totalMatches > 0;
        ResponseSearchNextButton.IsEnabled = totalMatches > 0;

        UpdateSearchCountText(totalMatches);
        ShowCurrentSearchMatch(query.Length);
    }

    private void
    MoveToSearchMatch(
        int direction)
    {
        var isRawMode = ResponseViewRawRadio?.IsChecked == true;
        var total = isRawMode ? _rawSearchMatchOffsets.Count : _cardSearchMatches.Count;

        if (total == 0)
        {
            return;
        }

        ClearSearchHighlight();

        _searchMatchIndex = (_searchMatchIndex + direction + total) % total;

        UpdateSearchCountText(total);
        ShowCurrentSearchMatch(ResponseSearchBox.Text?.Trim().Length ?? 0);
    }

    private void
    ShowCurrentSearchMatch(
        int queryLength)
    {
        if (_searchMatchIndex < 0)
        {
            return;
        }

        if (ResponseViewRawRadio?.IsChecked == true)
        {
            var offset = _rawSearchMatchOffsets[_searchMatchIndex];

            ResponseBodyEditor.Select(offset, queryLength);
            ResponseBodyEditor.ScrollToLine(
                ResponseBodyEditor.Document.GetLineByOffset(offset).LineNumber);

            return;
        }

        var match = _cardSearchMatches[_searchMatchIndex];

        match.Element.Background = SearchMatchBrush;

        ExpandAndScrollTo(match.Element, match.Ancestors);
    }

    private void
    ClearSearchHighlight()
    {
        if (_searchMatchIndex >= 0
            && _searchMatchIndex < _cardSearchMatches.Count)
        {
            _cardSearchMatches[_searchMatchIndex].Element.Background = Brushes.Transparent;
        }
    }

    private void
    UpdateSearchCountText(
        int totalMatches)
    {
        ResponseSearchCountText.Text =
            totalMatches == 0
                ? "0/0"
                : $"{_searchMatchIndex + 1}/{totalMatches}";
    }

    private static void
    ExpandAndScrollTo(
        FrameworkElement target,
        IReadOnlyList<Expander> ancestors)
    {
        foreach (var ancestor in ancestors)
        {
            ancestor.IsExpanded = true;
        }

        if (target is Expander self)
        {
            self.IsExpanded = true;
        }

        target.Dispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() => target.BringIntoView()));
    }

    private void
    ApplyPostResponseExtractions(
        string responseBody)
    {
        var rules =
            _extractions
                .Where(r => r.Enabled
                    && !string.IsNullOrWhiteSpace(r.Key)
                    && !string.IsNullOrWhiteSpace(r.Value))
                .ToList();

        Logger.Debug(
            $"ApiClientView: post-response extraction -- {rules.Count} active rule(s) "
            + $"({string.Join(", ", rules.Select(r => $"{r.Key}->{r.Value}"))}), "
            + $"selected environment = "
            + $"{(EnvironmentCombo.SelectedItem as EnvironmentSet)?.Name ?? "(none)"}.");

        if (rules.Count == 0)
        {
            Logger.Debug(
                "ApiClientView: extraction skipped -- no active rule on this request.");

            return;
        }

        if (EnvironmentCombo.SelectedItem is not EnvironmentSet environment
            || string.IsNullOrEmpty(environment.FilePath))
        {
            Logger.Debug(
                "ApiClientView: extraction skipped -- no environment (with file) selected.");

            return;
        }

        ApplyExtractionRules(rules, environment, responseBody);
    }

    // Factored out of ApplyPostResponseExtractions so the "Get Token" flow
    // (which has no request node selected in the tree, just a saved
    // environment.TokenRequestConfig) can apply extraction rules the same way.
    private void
    ApplyExtractionRules(
        List<HeaderItem> rules,
        EnvironmentSet environment,
        string responseBody)
    {
        JsonElement root;

        try
        {
            root = JsonDocument.Parse(responseBody).RootElement;
        }
        catch (JsonException ex)
        {
            Logger.Debug(
                $"ApiClientView: extraction skipped -- non-JSON response ({ex.Message}).");

            return;
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            Logger.Debug(
                $"ApiClientView: extraction skipped -- JSON response of type {root.ValueKind}, expected an object.");

            return;
        }

        var updated = 0;

        foreach (var rule in rules)
        {
            if (!TryResolveJsonPath(root, rule.Key, out var valueElement))
            {
                Logger.Debug(
                    $"ApiClientView: extraction -- path '{rule.Key}' not found in the response.");

                continue;
            }

            var value =
                valueElement.ValueKind switch
                {
                    JsonValueKind.String => valueElement.GetString() ?? "",
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.Null => "",
                    _ => valueElement.GetRawText()
                };

            var duplicates =
                environment.Variables
                    .Where(v => v.Key == rule.Value)
                    .ToList();

            var wasExisting = duplicates.Count > 0;

            if (duplicates.Count > 0)
            {
                var existing = duplicates[0];

                existing.Enabled = true;
                existing.Value = value;

                foreach (var duplicate in duplicates.Skip(1))
                {
                    Logger.Debug(
                        $"ApiClientView: extraction -- duplicate of variable '{rule.Value}' removed "
                        + $"(stale value='{MaskForLog(duplicate.Value)}').");

                    environment.Variables.Remove(duplicate);
                }
            }
            else
            {
                environment.Variables.Add(
                    new HeaderItem { Enabled = true, Key = rule.Value, Value = value });
            }

            Logger.Debug(
                $"ApiClientView: extraction -- '{rule.Key}' = '{value}' -> variable '{rule.Value}' "
                + $"({(wasExisting ? "updated" : "created")}).");

            updated++;
        }

        if (updated == 0)
        {
            Logger.Debug(
                "ApiClientView: extraction -- no rule matched a field of the response, nothing to save.");

            return;
        }

        try
        {
            _collectionStorage.SaveEnvironment(environment);

            Logger.Info(
                $"ApiClientView: environment '{environment.Name}' updated ({updated} variable(s) extracted from the response) -> file '{environment.FilePath}'.");
        }
        catch (Exception ex)
        {
            Logger.Error("ApiClientView: failed to update the environment after extraction.", ex);
        }
    }

    // Supports a dotted path into nested objects/arrays, e.g.
    // "Data.accessToken" or "items[0].id" -- a plain field name (no dots,
    // no brackets) still resolves exactly like the old top-level-only
    // lookup did.
    private static readonly Regex JsonPathSegmentPattern =
        new(@"^([^\[]*)((?:\[\d+\])*)$", RegexOptions.Compiled);

    private static readonly Regex JsonPathIndexPattern =
        new(@"\[(\d+)\]", RegexOptions.Compiled);

    private static bool
    TryResolveJsonPath(
        JsonElement root,
        string path,
        out JsonElement result)
    {
        var current = root;

        foreach (var segment in path.Split('.'))
        {
            var match = JsonPathSegmentPattern.Match(segment);

            if (!match.Success)
            {
                result = default;

                return false;
            }

            var fieldName = match.Groups[1].Value;

            if (!string.IsNullOrEmpty(fieldName))
            {
                if (current.ValueKind != JsonValueKind.Object
                    || !current.TryGetProperty(fieldName, out current))
                {
                    result = default;

                    return false;
                }
            }

            foreach (Match indexMatch in JsonPathIndexPattern.Matches(match.Groups[2].Value))
            {
                var index = int.Parse(indexMatch.Groups[1].Value);

                if (current.ValueKind != JsonValueKind.Array
                    || index >= current.GetArrayLength())
                {
                    result = default;

                    return false;
                }

                current = current[index];
            }
        }

        result = current;

        return true;
    }

    private static string
    MaskForLog(
        string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(empty)";
        }

        return value.Length <= 12
            ? value
            : $"{value[..12]}…({value.Length} chars)";
    }

    private AuthConfig
    BuildAuthConfig()
    {
        var type = AuthTypeCombo.SelectedIndex switch
        {
            1 => AuthType.None,
            2 => AuthType.Bearer,
            3 => AuthType.Basic,
            4 => AuthType.ApiKey,
            _ => AuthType.Inherit
        };

        return new AuthConfig
        {
            Type = type,
            BearerToken = BearerTokenTextBox.Text,
            Username = BasicUsernameTextBox.Text,
            Password = BasicPasswordBox.Password,
            ApiKeyName = ApiKeyNameTextBox.Text,
            ApiKeyValue = ApiKeyValueTextBox.Text
        };
    }

    private AuthConfig
    ResolveAuthConfigForSend()
    {
        var raw = BuildAuthConfig();

        return raw.Type != AuthType.Inherit
            ? raw
            : _currentRequestNode?.Parent?.ResolveEffectiveAuth()
                ?? new AuthConfig { Type = AuthType.None };
    }

    // Folder/collection-level default headers (set via "Folder Auth" ->
    // Default Headers) merged with the request's own -- a closer folder
    // overrides a farther ancestor, and the request's own header always
    // wins over any inherited one of the same name, even a disabled row
    // (the usual way to suppress an inherited header for one request).
    private List<HeaderItem>
    ResolveHeadersForSend()
    {
        var merged = new Dictionary<string, HeaderItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var header in
                 _currentRequestNode?.Parent?.ResolveInheritedDefaultHeaders()
                 ?? new List<HeaderItem>())
        {
            merged[header.Key] = header;
        }

        foreach (var header in _headers)
        {
            if (!string.IsNullOrWhiteSpace(header.Key))
            {
                merged[header.Key] = header;
            }
        }

        return merged.Values.ToList();
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "API Client",
                Summary = "Build and send HTTP requests, organized into collections (Postman-compatible).",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "COLLECTIONS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Collection", Description = "A folder tree of saved requests." },
                            new() { Term = "Inherit auth from parent", Description = "Uses the closest parent folder's auth instead of its own." },
                            new() { Term = "Settings (gear icon)", Description = "New/reload collections and environments, Value Labels." }
                        }
                    },
                    new()
                    {
                        Heading = "ENVIRONMENTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Environment", Description = "A set of {{key}} variables substituted into the URL, headers, and body." },
                            new() { Term = "Get Token", Description = "Runs that environment's configured auth request and stores the result." },
                            new() { Term = "Value Labels", Description = "Friendly names shown instead of a variable's raw value." }
                        }
                    },
                    new()
                    {
                        Heading = "REQUEST",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Path Variables", Description = ":placeholders detected in the URL, filled in below it." },
                            new() { Term = "Extraction", Description = "Pulls a field from the response into a variable, for chaining requests." }
                        }
                    }
                }
            });
    }
}
