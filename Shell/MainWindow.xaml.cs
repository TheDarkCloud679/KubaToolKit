using Amazon.Runtime.CredentialManagement;
using KubaToolKit.Infrastructure;
using KubaToolKit.Modules.ApiClient;
using KubaToolKit.Modules.CloudTrail;
using KubaToolKit.Modules.CloudWatchLogs;
using KubaToolKit.Modules.Dashboard;
using KubaToolKit.Modules.AtlassianSearch;
using KubaToolKit.Modules.S3Explorer;
using KubaToolKit.Modules.Sqs;
using KubaToolKit.Modules.StepFunctions;
using KubaToolKit.Modules.Interpreter;
using KubaToolKit.Modules.Architecture;
using KubaToolKit.Modules.SqlQueryBuilder;
using KubaToolKit.Shared.Behaviors;
using KubaToolKit.Shared.Services;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using KubaToolKit.Shared.Windows;

namespace KubaToolKit.Shell;

public partial class MainWindow
    : Window
{
    private readonly IReadOnlyList<IToolModule> _modules = ToolModuleRegistry.CreateModules();
    private readonly DashboardView _dashboardView;
    private readonly CloudWatchLogsView _cloudWatchView;
    private readonly CloudTrailView _cloudTrailView;
    private readonly S3ExplorerView _s3View;
    private readonly SqsView _sqsView;
    private readonly StepFunctionsView _stepFunctionsView;
    private readonly ApiClientView _apiClientView;
    private readonly AtlassianSearchView _atlassianSearchView;
    private readonly InterpreterView _interpreterView;
    private readonly ArchitectureView _architectureView;
    private readonly SqlQueryBuilderView _sqlQueryBuilderView;

    private readonly ProfileColorSettingsService _profileColorSettingsService = new();
    private ProfileColorSettings _profileColorSettings = new();

    private bool _windowLoaded = false;

    private const double PixelsPerNotch = 18;

    public MainWindow()
    {
        Logger.Info("MainWindow: InitializeComponent.");

        InitializeComponent();

        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;

        VersionTextBlock.Text =
            version != null
                ? $"v{version.Major}.{version.Minor}.{version.Build}"
                : "";

        _dashboardView = _modules.OfType<DashboardModule>().Single().TypedView;
        _cloudWatchView = _modules.OfType<CloudWatchLogsModule>().Single().TypedView;
        _cloudTrailView = _modules.OfType<CloudTrailModule>().Single().TypedView;
        _s3View = _modules.OfType<S3ExplorerModule>().Single().TypedView;
        _sqsView = _modules.OfType<SqsModule>().Single().TypedView;
        _stepFunctionsView = _modules.OfType<StepFunctionsModule>().Single().TypedView;
        _apiClientView = _modules.OfType<ApiClientModule>().Single().TypedView;
        _atlassianSearchView = _modules.OfType<AtlassianSearchModule>().Single().TypedView;
        _interpreterView = _modules.OfType<InterpreterModule>().Single().TypedView;
        _architectureView = _modules.OfType<ArchitectureModule>().Single().TypedView;
        _sqlQueryBuilderView = _modules.OfType<SqlQueryBuilderModule>().Single().TypedView;

        Logger.Debug($"MainWindow: {_modules.Count} module(s) instantiated.");

        foreach (var module in _modules)
        {
            module.View.Visibility = Visibility.Collapsed;
            ModuleHost.Children.Add(module.View);
        }

        _dashboardView.Visibility = Visibility.Visible;

        Logger.Info("MainWindow: constructor finished.");

        _cloudWatchView.GetDateRange =
            () => (StartDatePicker.SelectedDate, StartTimeTextBox.Text, EndDatePicker.SelectedDate, EndTimeTextBox.Text);

        Loaded += MainWindow_Loaded;
        PreviewMouseWheel += MainWindow_PreviewMouseWheel;
        Closing += MainWindow_Closing;
    }

    private void
MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        try
        {
            _cloudWatchView.CancelSearch();
            _cloudTrailView.CancelSearch();
            _s3View.CancelSearch();
        }
        catch { }

        // Popup windows (Project Info, Wiki, charts, viewers...) no longer
        // have Owner set -- that stopped minimizing the main window from
        // also minimizing them, but it also means they won't auto-close
        // with it anymore. Close them explicitly here so closing the main
        // window still quits the whole app, as before.
        foreach (var window in Application.Current.Windows.Cast<Window>().ToList())
        {
            if (!ReferenceEquals(window, this))
            {
                window.Close();
            }
        }
    }

    private async void
MainWindow_Loaded(
    object sender,
    RoutedEventArgs e)
    {
        try
        {
            LoadProfiles();

            var profile =
    ProfileCombo.SelectedItem?.ToString();

            _atlassianSearchView.SetProjectInfoProfile(profile);

            LoadPatterns();
            LoadCloudTrailAttributes();
            InitializeDates();

            // Before this, ModeRadio_Checked's own "don't touch anything
            // until the window has finished loading" guard (_windowLoaded)
            // left every CloudWatch-only control (DateRangeRow and
            // friends) sitting at its XAML-declared default of Visible --
            // including on Dashboard, the actual default tab -- for
            // however long the SSO await below took, which on a slow
            // login showed as those controls flashing in on startup
            // before disappearing. Established right away now, before
            // anything async runs, rather than only once SSO finishes.
            _windowLoaded =
                true;

            ModeRadio_Checked(
                this,
                new RoutedEventArgs());

            // Kick off AWS SSO auth right away rather than waiting for the
            // user to pick a profile in the main nav (nothing auto-selects
            // one -- see LoadProfiles) or for some module's own AWS call to
            // fail with "SSO expired" well after startup. The SSO session
            // this authenticates (kuba-sso) is shared across every profile
            // that references it, so any available profile works fine to
            // probe/trigger it with -- it doesn't have to be a selected one.
            var ssoProbeProfile =
                !string.IsNullOrWhiteSpace(profile)
                    ? profile
                    : (ProfileCombo.ItemsSource as IEnumerable<string>)?.FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(ssoProbeProfile))
            {
                await AwsSsoService
                    .EnsureLoggedIn(ssoProbeProfile);
            }

            Logger.Info("MainWindow: initial load finished.");
        }
        catch (Exception ex)
        {
            Logger.Error("MainWindow: initial load failed.", ex);

            AppMessageBox.Show(
                ex.ToString(),
                "Startup error");
        }
    }

    private void LoadProfiles()
    {
        var chain = new CredentialProfileStoreChain();
        var profiles =
            chain.ListProfiles()
                .Select(x => x.Name)
                .Where(x => x != "default")
                .OrderBy(x => x)
                .ToList();
        ProfileCombo.ItemsSource = profiles;

        _profileColorSettings = _profileColorSettingsService.Load();
        ProfileRiskBrushConverter.Overrides = _profileColorSettings.Colors;
    }

    private void LoadPatterns()
    {
        PatternCombo.ItemsSource = new List<string>
            {
                "",
                "4XX",
                "5XX",
                "Status Code",
                "ERROR",
                "TimeOut"
            };
        PatternCombo.SelectedIndex = 0;
    }

    private void LoadCloudTrailAttributes()
    {
        CloudTrailAttributeCombo.ItemsSource = CloudTrailAttributeOption.All;
        CloudTrailAttributeCombo.SelectedIndex = 0;
    }

    private void
InitializeDates()
    {
        var today = DateTime.Today;
        StartDatePicker.SelectedDate = today;
        EndDatePicker.SelectedDate = today.AddDays(1);
        StartTimeTextBox.Text = "00:00";
        EndTimeTextBox.Text = "00:00";
    }

    private void
SearchTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }
        SearchButton_Click(SearchButton, new RoutedEventArgs());
        e.Handled = true;
    }

    private void
    CloudWatchDebugModeCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        _cloudWatchView.SetDebugModeVisible(
            CloudWatchDebugModeCheckBox.IsChecked == true);
    }

    private void PatternCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = PatternCombo.SelectedItem?.ToString();
        if (!string.IsNullOrWhiteSpace(selected))
        {
            SearchTextBox.Text = selected;
        }

        _cloudWatchView.OnSearchTextChanged(SearchTextBox.Text);
    }

    private async void
    ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_windowLoaded)
        {
            return;
        }

        var profile =
            ProfileCombo.SelectedItem?.ToString();

        _atlassianSearchView.SetProjectInfoProfile(profile);

        if (S3ModeRadio?.IsChecked == true)
        {
            await _s3View.OnProfileChanged(profile);
        }
        else if (SqsModeRadio?.IsChecked == true)
        {
            await _sqsView.OnProfileChanged(profile);
        }
        else if (DashboardModeRadio?.IsChecked == true)
        {
            await _dashboardView.OnProfileChanged(profile);
        }
        else if (StepFunctionsModeRadio?.IsChecked == true)
        {
            await _stepFunctionsView.OnProfileChanged(profile);
        }
        else if (ApiClientModeRadio?.IsChecked == true)
        {
        }
        else if (InterpreterModeRadio?.IsChecked == true)
        {
        }
        else if (SqlQueryBuilderModeRadio?.IsChecked == true)
        {
        }
        else if (CloudWatchModeRadio?.IsChecked == true)
        {
            await LoadCloudWatchLogGroupsAsync(profile);
        }
        else
        {
        }
    }

    private void
    ConfigExportButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var window = new ConfigExportWindow { Owner = this };

        window.ShowDialog();

        if (window.ImportedSomething)
        {
            _atlassianSearchView.ReloadAfterExternalImport();
            _apiClientView.ReloadAfterExternalImport();
        }
    }

    private void
    ProfileColorButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (ProfileCombo.ItemsSource is not IEnumerable<string> profiles)
        {
            return;
        }

        var window =
            new ProfileColorPickerWindow(profiles, _profileColorSettingsService, _profileColorSettings)
            {
                Owner = this
            };

        window.ShowDialog();

        // Overrides is a static the converter reads from -- already
        // current since the picker saves into the same _profileColorSettings
        // instance, but the combo's already-realized items need an
        // explicit nudge to actually re-run the converter and repaint.
        ProfileCombo.Items.Refresh();
    }

    private async Task
    LoadCloudWatchLogGroupsAsync(string? profile)
    {
        SearchButton.IsEnabled = false;
        SearchButton.Content = "Loading log groups...";

        try
        {
            await _cloudWatchView.LoadLogGroupsAsync(profile);
        }
        finally
        {
            SearchButton.IsEnabled = true;
            SearchButton.Content = "Search";
        }
    }

    private async void
        SearchButton_Click(
            object sender,
            RoutedEventArgs e)
    {
        if (_cloudWatchView.IsSearchRunning)
        {
            _cloudWatchView.CancelSearch();
            return;
        }

        if (_cloudTrailView.IsSearchRunning)
        {
            _cloudTrailView.CancelSearch();
            return;
        }

        try
        {
            if (S3ModeRadio?.IsChecked == true)
            {
                _s3View.RedirectToLocalFilter();

                return;
            }

            if (SqsModeRadio?.IsChecked == true)
            {
                SearchButton.IsEnabled = false;

                try
                {
                    await _sqsView.RefreshAsync();
                }
                finally
                {
                    SearchButton.IsEnabled = true;
                }

                return;
            }

            if (DashboardModeRadio?.IsChecked == true)
            {
                SearchButton.IsEnabled = false;

                try
                {
                    await _dashboardView.RefreshAsync();
                }
                finally
                {
                    SearchButton.IsEnabled = true;
                }

                return;
            }

            if (StepFunctionsModeRadio?.IsChecked == true)
            {
                SearchButton.IsEnabled = false;

                try
                {
                    await _stepFunctionsView.RefreshAsync();
                }
                finally
                {
                    SearchButton.IsEnabled = true;
                }

                return;
            }

            if (ApiClientModeRadio?.IsChecked == true)
            {
                SearchButton.IsEnabled = false;

                try
                {
                    await _apiClientView.SendAsync();
                }
                finally
                {
                    SearchButton.IsEnabled = true;
                }

                return;
            }

            if (CloudTrailModeRadio?.IsChecked == true)
            {
                if (!TryGetValidatedTimeRange(out var ctProfile))
                {
                    return;
                }

                var attribute =
                    CloudTrailAttributeCombo.SelectedItem as CloudTrailAttributeOption
                    ?? CloudTrailAttributeOption.All[0];

                SearchButton.Content = "Cancel";

                try
                {
                    await _cloudTrailView.RunSearchAsync(
                        ctProfile,
                        attribute.Key,
                        SearchTextBox.Text,
                        StartDatePicker.SelectedDate,
                        StartTimeTextBox.Text,
                        EndDatePicker.SelectedDate,
                        EndTimeTextBox.Text);
                }
                finally
                {
                    SearchButton.Content = "Search";
                }

                return;
            }

            if (!TryGetValidatedTimeRange(out var profile))
            {
                return;
            }

            SearchButton.Content = "Cancel";

            try
            {
                await _cloudWatchView.RunSearchAsync(
                    profile,
                    SearchTextBox.Text,
                    StartDatePicker.SelectedDate,
                    StartTimeTextBox.Text,
                    EndDatePicker.SelectedDate,
                    EndTimeTextBox.Text);
            }
            finally
            {
                SearchButton.Content = "Search";
            }
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(ex.ToString(), "Search error");
        }
    }

    private bool
    TryGetValidatedTimeRange(
        out string profile)
    {
        profile =
            ProfileCombo.SelectedItem?.ToString()
            ?? "";

        if (string.IsNullOrWhiteSpace(profile))
        {
            AppMessageBox.Show(
                "Please select an AWS profile");

            return false;
        }

        if (!TimeSpan.TryParse(
                StartTimeTextBox.Text,
                out var startTime))
        {
            AppMessageBox.Show(
                "Invalid start time.\nExpected format: HH:mm",
                "Time error");

            return false;
        }

        if (!TimeSpan.TryParse(
                EndTimeTextBox.Text,
                out var endTime))
        {
            AppMessageBox.Show(
                "Invalid end time.\nExpected format: HH:mm",
                "Time error");

            return false;
        }

        if (startTime.TotalHours >= 24
            || endTime.TotalHours >= 24)
        {
            AppMessageBox.Show(
                "Hour must be between 00:00 and 23:59.",
                "Time error");

            return false;
        }

        if (StartDatePicker.SelectedDate == null
            || EndDatePicker.SelectedDate == null)
        {
            AppMessageBox.Show(
                "Please select dates.",
                "Date error");

            return false;
        }

        var startDateTime =
            StartDatePicker.SelectedDate.Value.Date + startTime;

        var endDateTime =
            EndDatePicker.SelectedDate.Value.Date + endTime;

        if (endDateTime <= startDateTime)
        {
            AppMessageBox.Show(
                "End date/time must be after start date/time.",
                "Date error");

            return false;
        }

        return true;
    }


    private async void
  ModeRadio_Checked(
      object sender,
      RoutedEventArgs e)
    {
        if (!_windowLoaded)
        {
            return;
        }

        bool isS3 =
            S3ModeRadio
                ?.IsChecked
            == true;

        bool isSqs =
            SqsModeRadio
                ?.IsChecked
            == true;

        bool isDashboard =
            DashboardModeRadio
                ?.IsChecked
            == true;

        bool isStepFunctions =
            StepFunctionsModeRadio
                ?.IsChecked
            == true;

        bool isApiClient =
            ApiClientModeRadio
                ?.IsChecked
            == true;

        bool isAtlassianSearch =
            AtlassianSearchModeRadio
                ?.IsChecked
            == true;

        bool isCloudTrail =
            CloudTrailModeRadio
                ?.IsChecked
            == true;

        bool isInterpreter =
            InterpreterModeRadio
                ?.IsChecked
            == true;

        bool isArchitecture =
            ArchitectureModeRadio
                ?.IsChecked
            == true;

        bool isSqlQueryBuilder =
            SqlQueryBuilderModeRadio
                ?.IsChecked
            == true;

        bool isCloudWatch =
            !isS3 && !isSqs && !isDashboard && !isStepFunctions && !isApiClient && !isAtlassianSearch && !isCloudTrail
            && !isInterpreter && !isArchitecture && !isSqlQueryBuilder;

        _dashboardView.Visibility =
            isDashboard ? Visibility.Visible : Visibility.Collapsed;

        _cloudWatchView.Visibility =
            isCloudWatch ? Visibility.Visible : Visibility.Collapsed;

        _cloudTrailView.Visibility =
            isCloudTrail ? Visibility.Visible : Visibility.Collapsed;

        _s3View.Visibility =
            isS3 ? Visibility.Visible : Visibility.Collapsed;

        _sqsView.Visibility =
            isSqs ? Visibility.Visible : Visibility.Collapsed;

        _stepFunctionsView.Visibility =
            isStepFunctions ? Visibility.Visible : Visibility.Collapsed;

        _apiClientView.Visibility =
            isApiClient ? Visibility.Visible : Visibility.Collapsed;

        _atlassianSearchView.Visibility =
            isAtlassianSearch ? Visibility.Visible : Visibility.Collapsed;

        _interpreterView.Visibility =
            isInterpreter ? Visibility.Visible : Visibility.Collapsed;

        _architectureView.Visibility =
            isArchitecture ? Visibility.Visible : Visibility.Collapsed;

        _sqlQueryBuilderView.Visibility =
            isSqlQueryBuilder ? Visibility.Visible : Visibility.Collapsed;

        UpdateProfileRowVisibility();

        DateRangeRow.Visibility =
            isCloudWatch || isCloudTrail ? Visibility.Visible : Visibility.Collapsed;

        PatternGroup.Visibility =
            isCloudWatch ? Visibility.Visible : Visibility.Collapsed;

        AttributeGroup.Visibility =
            isCloudTrail ? Visibility.Visible : Visibility.Collapsed;

        SearchGroup.Visibility =
            isCloudWatch || isCloudTrail || isS3 ? Visibility.Visible : Visibility.Collapsed;

        DateFieldsGroup.Visibility =
            isCloudWatch || isCloudTrail ? Visibility.Visible : Visibility.Collapsed;

        CloudWatchDebugToggle.Visibility =
            isCloudWatch ? Visibility.Visible : Visibility.Collapsed;

        SearchButton.Visibility =
            isCloudWatch || isCloudTrail || isS3 ? Visibility.Visible : Visibility.Collapsed;

        if (isS3)
        {
            await _s3View.OnProfileChanged(
                ProfileCombo.SelectedItem?.ToString());
        }
        else if (isSqs)
        {
            await _sqsView.OnProfileChanged(
                ProfileCombo.SelectedItem?.ToString());
        }
        else if (isDashboard)
        {
            await _dashboardView.OnProfileChanged(
                ProfileCombo.SelectedItem?.ToString());
        }
        else if (isStepFunctions)
        {
            await _stepFunctionsView.OnProfileChanged(
                ProfileCombo.SelectedItem?.ToString());
        }
        else if (isCloudWatch)
        {
            await LoadCloudWatchLogGroupsAsync(
                ProfileCombo.SelectedItem?.ToString());
        }
        else if (isAtlassianSearch)
        {
            _atlassianSearchView.SetProjectInfoProfile(
                ProfileCombo.SelectedItem?.ToString());
        }
    }

    // The main Profile combo is shared by every profile-scoped module --
    // shown (in its usual left-aligned spot) for all of them except API
    // Client, which isn't profile-scoped at all. Kept visible for all
    // three Atlassian tabs (Library/Wiki don't actually use it, only
    // Project Info does) rather than toggled per-tab, so the header
    // doesn't jump around when switching between them.
    private void
    UpdateProfileRowVisibility()
    {
        var isApiClient = ApiClientModeRadio?.IsChecked == true;
        var isInterpreter = InterpreterModeRadio?.IsChecked == true;
        var isArchitecture = ArchitectureModeRadio?.IsChecked == true;
        var isSqlQueryBuilder = SqlQueryBuilderModeRadio?.IsChecked == true;

        ProfilePatternSearchRow.Visibility =
            isApiClient || isInterpreter || isArchitecture || isSqlQueryBuilder
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    private void
MainWindow_PreviewMouseWheel(
    object sender,
    MouseWheelEventArgs e)
    {
        var dependencyObject =
            e.OriginalSource
            as DependencyObject;

        ScrollViewer? currentScroll =
            null;

        while (dependencyObject != null)
        {
            if (dependencyObject
                is ScrollViewer scrollViewer)
            {
                currentScroll =
                    scrollViewer;

                break;
            }

            // Text rendered via TextBlock.Inlines (e.g. the CloudWatch
            // results' JSON-highlighted message cells) can hand the wheel
            // event a Run as OriginalSource -- Run is a TextElement, not a
            // Visual/Visual3D, and VisualTreeHelper.GetParent throws on
            // it. Step up through the logical tree instead until back on
            // a real Visual, then resume walking the visual tree as before.
            dependencyObject =
                dependencyObject is Visual or Visual3D
                    ? VisualTreeHelper.GetParent(dependencyObject)
                    : LogicalTreeHelper.GetParent(dependencyObject);
        }

        if (currentScroll == null)
        {
            return;
        }

        // The nearest ScrollViewer (e.g. a DataGrid's own internal one)
        // may have nothing to scroll -- fall back to the next ScrollViewer
        // ancestor in that case (e.g. Project Info's section list),
        // rather than swallowing the wheel event for nothing. Each
        // candidate is checked for its own ScrollSpeedBehavior.
        // LinesPerNotch, not just the first one found, so a slowed-down
        // outer ScrollViewer still gets its own rate even when the wheel
        // started over a non-scrollable inner one (a DataGrid sized to
        // its content, say).
        if (TryScrollWithWheel(currentScroll, e))
        {
            e.Handled = true;

            return;
        }

        DependencyObject? parent =
            VisualTreeHelper
                .GetParent(
                    currentScroll);

        while (parent != null)
        {
            if (parent is ScrollViewer parentScroll && TryScrollWithWheel(parentScroll, e))
            {
                e.Handled = true;

                return;
            }

            parent =
                VisualTreeHelper
                    .GetParent(
                        parent);
        }
    }

    // Returns false (without moving anything) when this ScrollViewer has
    // no room left to scroll further in the requested direction, so the
    // caller can keep walking up to find one that does.
    private static bool
    TryScrollWithWheel(
        ScrollViewer scroll,
        MouseWheelEventArgs e)
    {
        var linesPerNotch = ScrollSpeedBehavior.GetLinesPerNotch(scroll);

        double pixelsPerNotch;

        if (linesPerNotch > 0)
        {
            pixelsPerNotch = linesPerNotch * 16;
        }
        else if (scroll.TemplatedParent is DataGrid && scroll.ViewportHeight > 0)
        {
            // A DataGrid's own internal ScrollViewer (now pixel-scrolling,
            // see the DataGrid style) pages by exactly what's currently
            // visible -- precise regardless of how many rows fit on
            // screen, instead of a fixed distance that read as "way too
            // far" the more rows a grid actually has loaded. Dragging the
            // scrollbar itself is still the fast way to cover more ground.
            pixelsPerNotch = scroll.ViewportHeight;
        }
        else
        {
            pixelsPerNotch = PixelsPerNotch;
        }

        bool scrollingUp = e.Delta > 0;
        bool atTop = scroll.VerticalOffset <= 0;
        bool atBottom = scroll.VerticalOffset >= scroll.ScrollableHeight;

        if ((!scrollingUp && atBottom) || (scrollingUp && atTop))
        {
            return false;
        }

        double delta = -e.Delta / 120.0 * pixelsPerNotch;

        scroll.ScrollToVerticalOffset(scroll.VerticalOffset + delta);

        return true;
    }
}
