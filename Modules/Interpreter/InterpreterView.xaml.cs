using KubaToolKit.Modules.Interpreter.Config;
using KubaToolKit.Modules.Interpreter.Stats;
using KubaToolKit.Modules.Interpreter.Stats.Decoding;
using KubaToolKit.Modules.Interpreter.Tables;
using KubaToolKit.Modules.Interpreter.Tables.Decoding;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KubaToolKit.Modules.Interpreter;

// Decodes proprietary binary table files natively, the same way QTable
// itself does -- reading each file's own XML definition (field by field,
// honoring <if>/<switch>/<array> exactly as QTable's engine would) --
// rather than shelling out to QTable.exe.
public partial class InterpreterView : UserControl
{
    private static readonly Regex TableFileExtensionPattern =
        new(@"^\.D\d{3}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly TableSettingsService _settingsService = new();
    private readonly TableValueLabelsService _valueLabelsService = new();

    private readonly List<TableFileItem> _tableFiles = new();

    private CancellationTokenSource? _decodeCts;

    private readonly StatSettingsService _statSettingsService = new();

    private readonly List<StatFileItem> _statFiles = new();

    private List<StatRecordResultItem> _statResults = new();

    private string? _cachedStatDefinitionsPath;
    private StatDefinitions? _cachedStatDefinitions;

    private CancellationTokenSource? _statDecodeCts;

    private readonly ConfigPaxSettingsService _configPaxSettingsService = new();
    private readonly ConfigFieldDescriptionsService _configFieldDescriptionsService = new();

    private List<ConfigParam>? _configParams;
    private List<DecodedField>? _configGenericFields;
    private string? _configRawFilePath;

    public InterpreterView()
    {
        InitializeComponent();

        // Not set via IsChecked="True" in XAML: that fires the Checked
        // event (-> RefreshResultsView) while InitializeComponent is
        // still connecting later-declared named elements, which crashed
        // the whole app on startup (ResultsGrid/NotesPanel were still
        // null at that point).
        ResultsViewGridRadio.IsChecked = true;

        // Cards, not Grid, by default here specifically: a stat record
        // is far more nested than a table's own fields (bitmaps inside
        // bitmaps, repeats of several fields at once), which reads as a
        // wall of mostly-blank rows in a flat grid but collapses
        // cleanly into Cards' own nested sections.
        StatResultsViewCardsRadio.IsChecked = true;
        StatOrderByTypeRadio.IsChecked = true;
        ConfigResultsViewCardsRadio.IsChecked = true;

        InterpreterPageTablesRadio.IsChecked = true;

        var lastConfigFolder = _configPaxSettingsService.Load().RootFolderPath;

        if (!string.IsNullOrWhiteSpace(lastConfigFolder) && Directory.Exists(lastConfigFolder))
        {
            LoadConfigFolder(lastConfigFolder);
        }
    }

    private void
    InterpreterPage_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (TablesPage == null || StatsPage == null || ConfigPage == null)
        {
            return;
        }

        var showStats = InterpreterPageStatsRadio?.IsChecked == true;
        var showConfig = InterpreterPageConfigRadio?.IsChecked == true;

        TablesPage.Visibility = !showStats && !showConfig ? Visibility.Visible : Visibility.Collapsed;
        StatsPage.Visibility = showStats ? Visibility.Visible : Visibility.Collapsed;
        ConfigPage.Visibility = showConfig ? Visibility.Visible : Visibility.Collapsed;
    }

    private TableFileItem?
    SelectedTableFile =>
        TableFilesListBox.SelectedItem as TableFileItem;

    private void
    RefreshTableFilesList()
    {
        var previouslySelected = SelectedTableFile?.Path;

        TableFilesListBox.ItemsSource = null;
        TableFilesListBox.ItemsSource = _tableFiles;

        TableFilesListBox.SelectedItem =
            _tableFiles.FirstOrDefault(f => f.Path == previouslySelected) ?? _tableFiles.FirstOrDefault();
    }

    private void
    AddTableFileButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var menu = AddTableFileButton.ContextMenu;

        // Opening a Button's ContextMenu from a Click handler (rather than
        // the usual right-click path) skips WPF's own placement logic, so
        // without this it anchors to the screen origin instead of the
        // button.
        menu.PlacementTarget = AddTableFileButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void
    AddTableFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose binary table file(s)",
            // Proprietary format, not .dat -- extensions vary (e.g.
            // ADV00004.D010), so default to showing everything rather
            // than guessing a pattern that would hide real files.
            Filter = "All files (*.*)|*.*|Proprietary table files (*.D*)|*.D*",
            Multiselect = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        AddFiles(dialog.FileNames);
    }

    private void
    AddTableFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder of table files" };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        // A real table-file folder is a mix of .D### data files and
        // unrelated stuff (logs, exports, whatever else lives there) --
        // only the former are table files QTable itself would open.
        var filesInFolder =
            Directory.GetFiles(dialog.FolderName)
                .Where(f => TableFileExtensionPattern.IsMatch(Path.GetExtension(f)))
                .ToArray();

        if (filesInFolder.Length == 0)
        {
            AppMessageBox.Show("That folder has no .D### table files in it.", "Interpreter");

            return;
        }

        AddFiles(filesInFolder);
    }

    private void
    AddFiles(
        IEnumerable<string> files)
    {
        var existing = _tableFiles.Select(f => f.Path).ToHashSet();

        foreach (var file in files)
        {
            if (existing.Add(file))
            {
                _tableFiles.Add(new TableFileItem { Path = file });
            }
        }

        RefreshTableFilesList();
    }

    private void
    InterpreterView_DragOver(
        object sender,
        DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            TableFilesDropOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
            TableFilesDropOverlay.Visibility = Visibility.Collapsed;
        }

        e.Handled = true;
    }

    private void
    InterpreterView_DragLeave(
        object sender,
        DragEventArgs e) =>
        TableFilesDropOverlay.Visibility = Visibility.Collapsed;

    private void
    InterpreterView_Drop(
        object sender,
        DragEventArgs e)
    {
        TableFilesDropOverlay.Visibility = Visibility.Collapsed;

        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        var dropped = (string[])e.Data.GetData(DataFormats.FileDrop);
        var toAdd = new List<string>();

        foreach (var path in dropped)
        {
            if (Directory.Exists(path))
            {
                // Same filter as "Add folder...": only the real table
                // files, not whatever else lives alongside them.
                toAdd.AddRange(
                    Directory.GetFiles(path).Where(f => TableFileExtensionPattern.IsMatch(Path.GetExtension(f))));
            }
            else if (File.Exists(path))
            {
                toAdd.Add(path);
            }
        }

        if (toAdd.Count == 0)
        {
            AppMessageBox.Show("No .D### table files found in what was dropped.", "Interpreter");

            return;
        }

        AddFiles(toAdd);
    }

    private void
    RemoveTableFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (SelectedTableFile == null)
        {
            return;
        }

        _tableFiles.Remove(SelectedTableFile);

        RefreshTableFilesList();
    }

    private void
    SettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var window = new TableSettingsWindow { Owner = Window.GetWindow(this) };

        window.ShowDialog();
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "Tables",
                Summary = "Decode binary table files (.D###) using their XML field definitions.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "FILES",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Add", Description = "Add a file, or every .D### file in a folder." },
                            new() { Term = "Decode", Description = "Reads the checked files and lists their fields below." }
                        }
                    },
                    new()
                    {
                        Heading = "SETTINGS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Settings", Description = "Points to the XML file(s) defining each table's fields." },
                            new() { Term = "Value Labels", Description = "Human-readable text for coded values, shown in Cards view." }
                        }
                    },
                    new()
                    {
                        Heading = "RESULTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Cards / Grid", Description = "Two views of a decoded file's fields." },
                            new() { Term = "Offset (byte/bit)", Description = "Where that field sits inside the binary file." }
                        }
                    }
                }
            });
    }

    private async void
    Decode_Click(
        object sender,
        RoutedEventArgs e)
    {
        var checkedFiles = _tableFiles.Where(f => f.IsChecked).ToList();

        if (checkedFiles.Count == 0)
        {
            AppMessageBox.Show("Check at least one file to decode.", "Interpreter");

            return;
        }

        var settings = _settingsService.Load();

        _decodeCts = new CancellationTokenSource();

        DecodeButton.Visibility = Visibility.Collapsed;
        CancelDecodeButton.Visibility = Visibility.Visible;
        DecodeProgressBar.Visibility = Visibility.Visible;
        DecodeProgressBar.Maximum = checkedFiles.Count;
        DecodeProgressBar.Value = 0;
        StatusText.Text = $"Decoding 0 / {checkedFiles.Count}...";
        ResultsSummaryListBox.ItemsSource = null;
        ResultsGrid.ItemsSource = null;
        NotesPanel.Visibility = Visibility.Collapsed;

        var progress =
            new Progress<(int Done, string FileName)>(
                p =>
                {
                    DecodeProgressBar.Value = p.Done;
                    StatusText.Text = $"Decoding {p.Done} / {checkedFiles.Count} -- {p.FileName}...";
                });

        List<FileDecodeResultItem> results;
        bool cancelled;

        try
        {
            // The definitions XML (and any <table> it resolves) is
            // cached after its first use, so running this off the UI
            // thread is what actually keeps the window responsive across
            // a large batch -- the per-file work itself is plain
            // synchronous file IO and XML walking. DecodeAll stops and
            // returns gracefully on cancellation rather than throwing, so
            // whatever already decoded is kept.
            results = await Task.Run(() => DecodeAll(checkedFiles, settings, progress, _decodeCts.Token));
            cancelled = _decodeCts.IsCancellationRequested;
        }
        finally
        {
            DecodeButton.Visibility = Visibility.Visible;
            CancelDecodeButton.Visibility = Visibility.Collapsed;
            DecodeProgressBar.Visibility = Visibility.Collapsed;
            _decodeCts?.Dispose();
            _decodeCts = null;
        }

        ResultsSummaryListBox.ItemsSource = results;

        var succeeded = results.Count(r => r.Result.Success);
        var totalValues = results.Where(r => r.Result.Success).Sum(r => r.Result.Fields.Count);

        StatusText.Text =
            cancelled
                ? $"Cancelled -- decoded {succeeded} of {checkedFiles.Count} file(s) before stopping."
                : checkedFiles.Count == 1
                    ? (succeeded == 1 ? $"Decoded {totalValues} value(s)." : "Decode failed -- see the list.")
                    : $"Decoded {succeeded} of {checkedFiles.Count} file(s), {totalValues} value(s) total.";

        ResultsSummaryListBox.SelectedItem = results.FirstOrDefault(r => r.Result.Success) ?? results.FirstOrDefault();
    }

    private void
    CancelDecodeButton_Click(
        object sender,
        RoutedEventArgs e) =>
        _decodeCts?.Cancel();

    private static List<FileDecodeResultItem>
    DecodeAll(
        List<TableFileItem> files,
        TableSettings settings,
        IProgress<(int Done, string FileName)> progress,
        CancellationToken cancellationToken)
    {
        var results = new List<FileDecodeResultItem>(files.Count);
        var done = 0;

        foreach (var file in files)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            progress.Report((done, file.FileName));

            TableDecodeResult result;

            try
            {
                result =
                    File.Exists(file.Path)
                        ? TableFileDecoder.Decode(file.Path, settings, cancellationToken)
                        : TableDecodeResult.Failure("File no longer exists.");
            }
            catch (Exception ex)
            {
                Logger.Error($"InterpreterView: decode failed for '{file.Path}'.", ex);

                result = TableDecodeResult.Failure($"Decode failed: {ex.Message}");
            }

            results.Add(new FileDecodeResultItem { FileName = file.FileName, Result = result });

            done++;
            progress.Report((done, file.FileName));
        }

        return results;
    }

    private void
    ResultsSummaryListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e) =>
        RefreshResultsView();

    private void
    ResultsViewMode_Changed(
        object sender,
        RoutedEventArgs e) =>
        RefreshResultsView();

    private void
    RefreshResultsView()
    {
        if (ResultsSummaryListBox == null
            || ResultsGrid == null
            || ResultsCardsContent == null
            || ResultsCardsScroll == null
            || NotesPanel == null)
        {
            return;
        }

        var selected = ResultsSummaryListBox.SelectedItem as FileDecodeResultItem;

        if (selected == null)
        {
            ResultsGrid.ItemsSource = null;
            ResultsCardsContent.Content = null;
            NotesPanel.Visibility = Visibility.Collapsed;

            return;
        }

        if (selected.Result.Notes.Count > 0)
        {
            NotesList.ItemsSource = selected.Result.Notes;
            NotesPanel.Visibility = Visibility.Visible;
        }
        else
        {
            NotesPanel.Visibility = Visibility.Collapsed;
        }

        if (ResultsViewGridRadio?.IsChecked == true)
        {
            ResultsGrid.Visibility = Visibility.Visible;
            ResultsCardsScroll.Visibility = Visibility.Collapsed;
            ResultsGrid.ItemsSource = selected.Result.Fields;

            return;
        }

        ResultsGrid.Visibility = Visibility.Collapsed;
        ResultsCardsScroll.Visibility = Visibility.Visible;

        var valueLabels = _valueLabelsService.Load();

        ValueLabelsWarningIcon.Visibility =
            _valueLabelsService.LastError != null ? Visibility.Visible : Visibility.Collapsed;

        ValueLabelsWarningIcon.ToolTip =
            _valueLabelsService.LastError != null
                ? $"Invalid value labels file, no labels applied: {_valueLabelsService.LastError}"
                : null;

        ResultsCardsContent.Content =
            TableCardViewBuilder.Build(selected.Result.Fields, valueLabels)
            ?? new TextBlock
            {
                Text = "No fields decoded.",
                FontStyle = FontStyles.Italic,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(8)
            };
    }

    private void
    OpenValueLabels_Click(
        object sender,
        RoutedEventArgs e)
    {
        _valueLabelsService.Load();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = TableValueLabelsService.ValueLabelsFile,
                UseShellExecute = true
            });
    }

    // ------------------------------------------------------------------
    // Stats
    // ------------------------------------------------------------------

    private StatFileItem?
    SelectedStatFile =>
        StatFilesListBox.SelectedItem as StatFileItem;

    private void
    RefreshStatFilesList()
    {
        var previouslySelected = SelectedStatFile?.Path;

        StatFilesListBox.ItemsSource = null;
        StatFilesListBox.ItemsSource = _statFiles;

        StatFilesListBox.SelectedItem =
            _statFiles.FirstOrDefault(f => f.Path == previouslySelected) ?? _statFiles.FirstOrDefault();
    }

    private void
    AddStatFileButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var menu = AddStatFileButton.ContextMenu;

        menu.PlacementTarget = AddStatFileButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void
    AddStatFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog =
            new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose stat file(s)",
                Filter = "All files (*.*)|*.*",
                Multiselect = true
            };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        AddStatFiles(dialog.FileNames);
    }

    private void
    AddStatFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder of stat files" };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var filesInFolder = Directory.GetFiles(dialog.FolderName);

        if (filesInFolder.Length == 0)
        {
            AppMessageBox.Show("That folder has no files in it.", "Interpreter");

            return;
        }

        AddStatFiles(filesInFolder);
    }

    private void
    AddStatFiles(
        IEnumerable<string> files)
    {
        var existing = _statFiles.Select(f => f.Path).ToHashSet();

        foreach (var file in files)
        {
            if (existing.Add(file))
            {
                _statFiles.Add(new StatFileItem { Path = file });
            }
        }

        RefreshStatFilesList();
    }

    private void
    StatsPage_DragOver(
        object sender,
        DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            StatFilesDropOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
            StatFilesDropOverlay.Visibility = Visibility.Collapsed;
        }

        e.Handled = true;
    }

    private void
    StatsPage_DragLeave(
        object sender,
        DragEventArgs e) =>
        StatFilesDropOverlay.Visibility = Visibility.Collapsed;

    private void
    StatsPage_Drop(
        object sender,
        DragEventArgs e)
    {
        StatFilesDropOverlay.Visibility = Visibility.Collapsed;

        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        var dropped = (string[])e.Data.GetData(DataFormats.FileDrop);
        var toAdd = new List<string>();

        foreach (var path in dropped)
        {
            if (Directory.Exists(path))
            {
                toAdd.AddRange(Directory.GetFiles(path));
            }
            else if (File.Exists(path))
            {
                toAdd.Add(path);
            }
        }

        if (toAdd.Count == 0)
        {
            AppMessageBox.Show("No files found in what was dropped.", "Interpreter");

            return;
        }

        AddStatFiles(toAdd);
    }

    private void
    RemoveStatFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (SelectedStatFile == null)
        {
            return;
        }

        _statFiles.Remove(SelectedStatFile);

        RefreshStatFilesList();
    }

    private void
    StatsSettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var window = new StatSettingsWindow { Owner = Window.GetWindow(this) };

        window.ShowDialog();

        _cachedStatDefinitions = null;
        _cachedStatDefinitionsPath = null;
    }

    private void
    StatsHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "Stats",
                Summary = "Decode VisuStat stat files using VisuStat's own config -- its own back-to-back records (alarms, sales, validations...), each with its own fields.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "FILES",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Add", Description = "Add a file, or every file in a folder." },
                            new() { Term = "Decode", Description = "Reads the checked files' records and lists them below." }
                        }
                    },
                    new()
                    {
                        Heading = "SETTINGS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Settings", Description = "Points to VisuStat's own root config file." },
                            new() { Term = "Device", Description = "Which equipment's value-label lists to use." }
                        }
                    },
                    new()
                    {
                        Heading = "RESULTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Record", Description = "One entry in the file -- an alarm, a sale, a validation..." },
                            new() { Term = "Cards / Grid", Description = "Two views of a record's fields." }
                        }
                    }
                }
            });
    }

    private async void
    StatDecode_Click(
        object sender,
        RoutedEventArgs e)
    {
        var checkedFiles = _statFiles.Where(f => f.IsChecked).ToList();

        if (checkedFiles.Count == 0)
        {
            AppMessageBox.Show("Check at least one file to decode.", "Interpreter");

            return;
        }

        var settings = _statSettingsService.Load();

        if (string.IsNullOrWhiteSpace(settings.DefinitionsRootPath))
        {
            AppMessageBox.Show("Set VisuStat's root config file in Settings first.", "Interpreter");

            return;
        }

        StatDefinitions definitions;

        try
        {
            if (_cachedStatDefinitions == null || _cachedStatDefinitionsPath != settings.DefinitionsRootPath)
            {
                _cachedStatDefinitions = StatXmlLoader.Load(settings.DefinitionsRootPath);
                _cachedStatDefinitionsPath = settings.DefinitionsRootPath;
            }

            definitions = _cachedStatDefinitions;
        }
        catch (Exception ex)
        {
            Logger.Error("InterpreterView: failed to load VisuStat config.", ex);

            AppMessageBox.Show($"Couldn't load VisuStat's config: {ex.Message}", "Interpreter");

            return;
        }

        _statDecodeCts = new CancellationTokenSource();

        StatDecodeButton.Visibility = Visibility.Collapsed;
        StatCancelDecodeButton.Visibility = Visibility.Visible;
        StatDecodeProgressBar.Visibility = Visibility.Visible;
        StatDecodeProgressBar.Maximum = checkedFiles.Count;
        StatDecodeProgressBar.Value = 0;
        StatStatusText.Text = $"Decoding 0 / {checkedFiles.Count}...";
        StatResultsSummaryListBox.ItemsSource = null;
        StatResultsGrid.ItemsSource = null;
        StatNotesPanel.Visibility = Visibility.Collapsed;

        var progress =
            new Progress<(int Done, string FileName)>(
                p =>
                {
                    StatDecodeProgressBar.Value = p.Done;
                    StatStatusText.Text = $"Decoding {p.Done} / {checkedFiles.Count} -- {p.FileName}...";
                });

        List<StatRecordResultItem> results;
        bool cancelled;

        try
        {
            results =
                await Task.Run(
                    () => StatDecodeAll(checkedFiles, definitions, settings.Config, progress, _statDecodeCts.Token));

            cancelled = _statDecodeCts.IsCancellationRequested;
        }
        finally
        {
            StatDecodeButton.Visibility = Visibility.Visible;
            StatCancelDecodeButton.Visibility = Visibility.Collapsed;
            StatDecodeProgressBar.Visibility = Visibility.Collapsed;
            _statDecodeCts?.Dispose();
            _statDecodeCts = null;
        }

        _statResults = results;
        ApplyStatResultsOrder();

        StatStatusText.Text =
            cancelled
                ? $"Cancelled -- decoded {results.Count} record(s) before stopping."
                : $"Decoded {results.Count} record(s) across {checkedFiles.Count} file(s).";

        StatResultsSummaryListBox.SelectedItem = results.FirstOrDefault();
    }

    private void
    StatRecordsOrder_Changed(
        object sender,
        RoutedEventArgs e) =>
        ApplyStatResultsOrder();

    private void
    ApplyStatResultsOrder()
    {
        if (StatResultsSummaryListBox == null)
        {
            return;
        }

        var previouslySelected = StatResultsSummaryListBox.SelectedItem as StatRecordResultItem;

        if (StatOrderByTypeRadio?.IsChecked != true)
        {
            StatResultsSummaryListBox.ItemsSource = _statResults;
        }
        else
        {
            var view = new ListCollectionView(_statResults);

            view.SortDescriptions.Add(new SortDescription(nameof(StatRecordResultItem.Description), ListSortDirection.Ascending));
            view.SortDescriptions.Add(new SortDescription(nameof(StatRecordResultItem.Index), ListSortDirection.Ascending));
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(StatRecordResultItem.Description)));

            StatResultsSummaryListBox.ItemsSource = view;
        }

        if (previouslySelected != null)
        {
            StatResultsSummaryListBox.SelectedItem = previouslySelected;
        }
    }

    private void
    StatCancelDecodeButton_Click(
        object sender,
        RoutedEventArgs e) =>
        _statDecodeCts?.Cancel();

    private static List<StatRecordResultItem>
    StatDecodeAll(
        List<StatFileItem> files,
        StatDefinitions definitions,
        string config,
        IProgress<(int Done, string FileName)> progress,
        CancellationToken cancellationToken)
    {
        var results = new List<StatRecordResultItem>();
        var done = 0;

        foreach (var file in files)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            progress.Report((done, file.FileName));

            try
            {
                var bytes = File.ReadAllBytes(file.Path);
                var fileResult = StatInterpreter.Decode(bytes, definitions, config);

                results.AddRange(
                    fileResult.Records.Select(
                        record => new StatRecordResultItem { FileName = file.FileName, Record = record }));
            }
            catch (Exception ex)
            {
                Logger.Error($"InterpreterView: stat decode failed for '{file.Path}'.", ex);
            }

            done++;
            progress.Report((done, file.FileName));

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }

        return results;
    }

    private void
    StatResultsSummaryListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e) =>
        RefreshStatResultsView();

    private void
    StatResultsViewMode_Changed(
        object sender,
        RoutedEventArgs e) =>
        RefreshStatResultsView();

    private void
    RefreshStatResultsView()
    {
        if (StatResultsSummaryListBox == null
            || StatResultsGrid == null
            || StatResultsCardsContent == null
            || StatResultsCardsScroll == null
            || StatNotesPanel == null)
        {
            return;
        }

        var selected = StatResultsSummaryListBox.SelectedItem as StatRecordResultItem;

        if (selected == null)
        {
            StatResultsGrid.ItemsSource = null;
            StatResultsCardsContent.Content = null;
            StatNotesPanel.Visibility = Visibility.Collapsed;

            return;
        }

        StatNotesPanel.Visibility = Visibility.Collapsed;

        if (StatResultsViewGridRadio?.IsChecked == true)
        {
            StatResultsGrid.Visibility = Visibility.Visible;
            StatResultsCardsScroll.Visibility = Visibility.Collapsed;
            StatResultsGrid.ItemsSource = selected.Record.Fields;

            return;
        }

        StatResultsGrid.Visibility = Visibility.Collapsed;
        StatResultsCardsScroll.Visibility = Visibility.Visible;

        StatResultsCardsContent.Content =
            TableCardViewBuilder.Build(selected.Record.Fields, new Dictionary<string, Dictionary<string, string>>())
            ?? new TextBlock
            {
                Text = "No fields decoded.",
                FontStyle = FontStyles.Italic,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(8)
            };
    }

    // ------------------------------------------------------------------
    // Config
    // ------------------------------------------------------------------

    private static readonly HashSet<string> ConfigTextExtensions = new(StringComparer.OrdinalIgnoreCase) { ".xml", ".json", ".txt" };
    private static readonly HashSet<string> ConfigImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".bmp", ".jpg", ".jpeg", ".gif", ".ico" };
    private const long ConfigTextPreviewMaxBytes = 2 * 1024 * 1024;

    private static readonly Dictionary<string, string> ConfigProfileLabels =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["inspection"] = "PDC",
            ["saleretailer"] = "TPVS",
            ["salevalidation"] = "PDVV"
        };

    private void
    OpenConfigFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a PAX config folder" };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        LoadConfigFolder(dialog.FolderName);

        _configPaxSettingsService.Save(new ConfigPaxSettings { RootFolderPath = dialog.FolderName });
    }

    private void
    LoadConfigFolder(
        string folderPath)
    {
        var rootNodes = ConfigTreeBuilder.Build(folderPath);

        ConfigRootPathText.Text = folderPath;

        BuildConfigProfilePanel(rootNodes);
        ShowConfigNodeContent(null);
    }

    private void
    BuildConfigProfilePanel(
        ObservableCollection<ConfigTreeNode> rootNodes)
    {
        ConfigProfilePanel.Children.Clear();

        var profiles = rootNodes.Where(n => n.IsDirectory).ToList();

        // Only one (or no) top-level folder: nothing to narrow down to,
        // so just show the whole tree as-is, same as before this.
        if (profiles.Count <= 1)
        {
            ConfigProfilePanel.Visibility = Visibility.Collapsed;
            ConfigTreeView.ItemsSource = rootNodes;

            return;
        }

        ConfigProfilePanel.Visibility = Visibility.Visible;

        foreach (var profile in profiles)
        {
            var radio =
                new RadioButton
                {
                    Content = ConfigProfileLabels.GetValueOrDefault(profile.Name, profile.Name),
                    GroupName = "ConfigProfile",
                    Style = (Style)FindResource("NavPillRadioButtonStyle"),
                    Padding = new Thickness(12, 5, 12, 5),
                    Margin = new Thickness(0, 0, 6, 0),
                    Tag = profile
                };

            radio.Checked += ConfigProfileRadio_Checked;

            ConfigProfilePanel.Children.Add(radio);
        }

        ((RadioButton)ConfigProfilePanel.Children[0]).IsChecked = true;
    }

    private void
    ConfigProfileRadio_Checked(
        object sender,
        RoutedEventArgs e)
    {
        if ((sender as RadioButton)?.Tag is not ConfigTreeNode profile)
        {
            return;
        }

        ConfigTreeView.ItemsSource = profile.Children;
        ShowConfigNodeContent(null);
    }

    private void
    OpenConfigFieldDescriptions_Click(
        object sender,
        RoutedEventArgs e)
    {
        _configFieldDescriptionsService.Load();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = ConfigFieldDescriptionsService.DescriptionsFile,
                UseShellExecute = true
            });
    }

    private void
    ConfigHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "Config",
                Summary = "Browse a PAX project's own config export -- its merge/*.xml settings (one value per line, with the layer it came from) and the other files alongside them.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "FOLDER",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Open folder...", Description = "Opens a PRD/project export folder; remembered for next time." },
                            new() { Term = "Tree", Description = "Mirrors the folder as-is -- profiles, then their own files." }
                        }
                    },
                    new()
                    {
                        Heading = "CONTENT",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Level", Description = "Which layer a value came from: default, product, project, user, forced." },
                            new() { Term = "Field descriptions", Description = "Hover a field's name for a short explanation, when one is known." },
                            new() { Term = "Other files", Description = "Shown as text, an image preview, or just file info for anything else." }
                        }
                    }
                }
            });
    }

    private void
    ConfigTreeView_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e) =>
        ShowConfigNodeContent(e.NewValue as ConfigTreeNode);

    private void
    ShowConfigNodeContent(
        ConfigTreeNode? node)
    {
        ConfigParamsGrid.Visibility = Visibility.Collapsed;
        ConfigParamsCardsScroll.Visibility = Visibility.Collapsed;
        ConfigTextBox.Visibility = Visibility.Collapsed;
        ConfigImagePreviewBorder.Visibility = Visibility.Collapsed;
        ConfigPlaceholderText.Visibility = Visibility.Collapsed;
        ConfigResultsViewTogglePanel.Visibility = Visibility.Collapsed;
        _configParams = null;
        _configGenericFields = null;
        _configRawFilePath = null;

        if (node == null)
        {
            ConfigPlaceholderText.Text = "Open a folder, then select a file on the left.";
            ConfigPlaceholderText.Visibility = Visibility.Visible;

            return;
        }

        if (node.IsDirectory)
        {
            ConfigPlaceholderText.Text = $"{node.Name} -- {node.Children.Count} item(s).";
            ConfigPlaceholderText.Visibility = Visibility.Visible;

            return;
        }

        var extension = Path.GetExtension(node.FullPath);

        if (string.Equals(extension, ".xml", StringComparison.OrdinalIgnoreCase))
        {
            if (ConfigMergeFileLoader.TryLoad(node.FullPath, out var parameters))
            {
                _configParams = parameters;
                ShowConfigToggleFor(showGrid: true);

                return;
            }

            // Not that narrow param/value/level shape -- still interpreted
            // and shown through the same Cards system, just built from
            // the file's own general element/attribute structure instead.
            var genericFields = ConfigXmlCardBuilder.TryBuild(node.FullPath);

            if (genericFields != null)
            {
                _configGenericFields = genericFields;
                _configRawFilePath = node.FullPath;
                ShowConfigToggleFor(showGrid: false);

                return;
            }
        }

        if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
        {
            var jsonFields = ConfigJsonCardBuilder.TryBuild(node.FullPath);

            if (jsonFields != null)
            {
                _configGenericFields = jsonFields;
                _configRawFilePath = node.FullPath;
                ShowConfigToggleFor(showGrid: false);

                return;
            }
        }

        if (ConfigImageExtensions.Contains(extension))
        {
            ShowConfigImagePreview(node.FullPath);

            return;
        }

        if (ConfigTextExtensions.Contains(extension))
        {
            ShowConfigTextPreview(node.FullPath);

            return;
        }

        ConfigPlaceholderText.Text = TryGetFileSize(node.FullPath, out var size)
            ? $"{node.Name} -- {size:N0} byte(s). Not a format this view previews."
            : $"{node.Name} -- couldn't read this file.";

        ConfigPlaceholderText.Visibility = Visibility.Visible;
    }

    // Cards/Grid for a merge file (its Level column is unique to that
    // shape); Cards/Raw for anything else interpreted generically --
    // the toggle itself is the same pair of pill buttons either way,
    // just showing whichever second option applies, always landing
    // back on Cards for the newly selected file.
    private void
    ShowConfigToggleFor(
        bool showGrid)
    {
        ConfigResultsViewTogglePanel.Visibility = Visibility.Visible;
        ConfigResultsViewGridRadio.Visibility = showGrid ? Visibility.Visible : Visibility.Collapsed;
        ConfigResultsViewRawRadio.Visibility = showGrid ? Visibility.Collapsed : Visibility.Visible;

        ConfigResultsViewCardsRadio.IsChecked = true;

        RefreshConfigContentView();
    }

    private void
    ConfigResultsViewMode_Changed(
        object sender,
        RoutedEventArgs e) =>
        RefreshConfigContentView();

    private void
    RefreshConfigContentView()
    {
        if (_configParams != null)
        {
            RefreshConfigParamsView();

            return;
        }

        if (_configGenericFields != null)
        {
            RefreshConfigGenericView();
        }
    }

    private void
    RefreshConfigParamsView()
    {
        if (_configParams == null)
        {
            return;
        }

        if (ConfigResultsViewGridRadio?.IsChecked == true)
        {
            ConfigParamsCardsScroll.Visibility = Visibility.Collapsed;
            ConfigParamsGrid.ItemsSource = _configParams;
            ConfigParamsGrid.Visibility = Visibility.Visible;

            return;
        }

        ConfigParamsGrid.Visibility = Visibility.Collapsed;
        ConfigParamsCardsScroll.Visibility = Visibility.Visible;

        var fields =
            _configParams
                .Select(
                    p =>
                        new DecodedField
                        {
                            Name = p.Name,
                            Value = p.Level.HasValue ? $"{p.Value} ({p.LevelLabel})" : p.Value,
                            Type = "",
                            SizeBits = 0,
                            OffsetBytes = 0,
                            OffsetBits = 0,
                            Depth = 0
                        })
                .ToList();

        ConfigParamsCardsContent.Content =
            TableCardViewBuilder.Build(fields, new Dictionary<string, Dictionary<string, string>>(), _configFieldDescriptionsService.Load())
            ?? new TextBlock
            {
                Text = "No parameters in this file.",
                FontStyle = FontStyles.Italic,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(8)
            };
    }

    // Any other xml or json file -- interpreted via its own general
    // element/attribute (or property) structure (ConfigXmlCardBuilder/
    // ConfigJsonCardBuilder) rather than the merge-specific param/
    // value/level shape; Raw falls back to the same plain-text view
    // non-interpreted files get, reading straight from disk.
    private void
    RefreshConfigGenericView()
    {
        if (_configGenericFields == null)
        {
            return;
        }

        if (ConfigResultsViewRawRadio?.IsChecked == true)
        {
            ConfigParamsCardsScroll.Visibility = Visibility.Collapsed;

            if (_configRawFilePath != null)
            {
                ShowConfigTextPreview(_configRawFilePath);
            }

            return;
        }

        ConfigTextBox.Visibility = Visibility.Collapsed;
        ConfigParamsCardsScroll.Visibility = Visibility.Visible;

        ConfigParamsCardsContent.Content =
            TableCardViewBuilder.Build(_configGenericFields, new Dictionary<string, Dictionary<string, string>>(), _configFieldDescriptionsService.Load())
            ?? new TextBlock
            {
                Text = "Nothing to show in this file.",
                FontStyle = FontStyles.Italic,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(8)
            };
    }

    private void
    ShowConfigTextPreview(
        string filePath)
    {
        if (!TryGetFileSize(filePath, out var size))
        {
            ConfigPlaceholderText.Text = $"{Path.GetFileName(filePath)} -- couldn't read this file.";
            ConfigPlaceholderText.Visibility = Visibility.Visible;

            return;
        }

        if (size > ConfigTextPreviewMaxBytes)
        {
            ConfigPlaceholderText.Text = $"{Path.GetFileName(filePath)} -- {size:N0} byte(s), too large to preview.";
            ConfigPlaceholderText.Visibility = Visibility.Visible;

            return;
        }

        try
        {
            ConfigTextBox.Text = File.ReadAllText(filePath);
            ConfigTextBox.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Logger.Error($"InterpreterView: failed to read config file '{filePath}'.", ex);

            ConfigPlaceholderText.Text = $"{Path.GetFileName(filePath)} -- couldn't read this file.";
            ConfigPlaceholderText.Visibility = Visibility.Visible;
        }
    }

    private void
    ShowConfigImagePreview(
        string filePath)
    {
        try
        {
            var image = new BitmapImage();

            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(filePath);
            image.EndInit();

            ConfigImagePreview.Source = image;
            ConfigImagePreviewBorder.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Logger.Error($"InterpreterView: failed to preview image '{filePath}'.", ex);

            ConfigPlaceholderText.Text = $"{Path.GetFileName(filePath)} -- couldn't preview this image.";
            ConfigPlaceholderText.Visibility = Visibility.Visible;
        }
    }

    private static bool
    TryGetFileSize(
        string filePath,
        out long size)
    {
        try
        {
            size = new FileInfo(filePath).Length;

            return true;
        }
        catch
        {
            size = 0;

            return false;
        }
    }
}
