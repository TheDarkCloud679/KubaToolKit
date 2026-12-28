using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace KubaToolKit.Modules.SqlQueryBuilder;

public partial class SqlQueryBuilderView
    : UserControl
{
    private readonly LexiconCatalogService _catalogService = new();
    private readonly TableValueLabelsService _valueLabelsService = new();
    private List<LexiconTableRowViewModel> _rows = new();

    // Tables the user checked, in the order checked -- the first is the
    // base FROM table for Compose(); every later one gets its own join-type
    // picker (see Row_PropertyChanged).
    private readonly List<LexiconTableRowViewModel> _checkedOrder = new();

    public SqlQueryBuilderView()
    {
        InitializeComponent();

        LoadCatalog();
    }

    private void
    LoadCatalog()
    {
        var catalog = _catalogService.Load();

        // LexiconCatalogService.Load() seeds the known entries into this
        // same file before returning, so this always has them.
        var valueLabels = _valueLabelsService.Load();

        var tableById =
            catalog.Tables.ToDictionary(t => t.Id, t => t, StringComparer.OrdinalIgnoreCase);

        _rows =
            catalog.Tables
                .Select(t =>
                {
                    var columns =
                        t.Columns
                            .Select(c =>
                            {
                                string? tooltip = null;

                                if (valueLabels.TryGetValue($"{t.Table}.{c.Name}", out var codes) && codes.Count > 0)
                                {
                                    tooltip = string.Join("\n", codes.Select(kv => $"{kv.Key} = {kv.Value}"));
                                }

                                return new LexiconColumnRowViewModel(c.Name, c.Description, tooltip);
                            })
                            .ToList();

                    var links =
                        t.Links
                            .Select(l => new LinkDisplayViewModel
                            {
                                TargetDescription =
                                    tableById.TryGetValue(l.TargetId, out var target)
                                        ? target.Description
                                        : l.TargetId,
                                On = l.On,
                                LinkDescription = l.Description,
                                ConfirmedForeignKey = l.ConfirmedForeignKey
                            })
                            .ToList();

                    var row = new LexiconTableRowViewModel(t, columns, links);

                    row.PropertyChanged += Row_PropertyChanged;

                    return row;
                })
                .ToList();

        _checkedOrder.Clear();

        TablesItemsControl.ItemsSource = _rows;

        SqlOutputTextBox.Text = "";

        ErrorTextBlock.Visibility = Visibility.Collapsed;

        if (!string.IsNullOrWhiteSpace(_catalogService.LastError))
        {
            AppMessageBox.Show(
                $"Erreur de lecture de {LexiconCatalogService.CatalogFile} :\n\n{_catalogService.LastError}",
                "Lexique des tables");
        }
    }

    private void
    Row_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LexiconTableRowViewModel.IsSelected)
            || sender is not LexiconTableRowViewModel row)
        {
            return;
        }

        if (row.IsSelected)
        {
            if (!_checkedOrder.Contains(row))
            {
                _checkedOrder.Add(row);
            }
        }
        else
        {
            _checkedOrder.Remove(row);
        }

        for (var i = 0; i < _checkedOrder.Count; i++)
        {
            _checkedOrder[i].ShowJoinTypePicker = i > 0;
        }
    }

    private void
    ReloadButton_Click(
        object sender,
        RoutedEventArgs e) =>
        LoadCatalog();

    private void
    OpenCatalogFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        // Make sure the file exists (and is seeded) before trying to open it.
        _catalogService.Load();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = LexiconCatalogService.CatalogFile,
                UseShellExecute = true
            });
    }

    private void
    OpenDescriptionsFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        // Make sure the file exists (and is seeded from the current
        // schema's own descriptions) before trying to open it.
        new LexiconDescriptionsService().Load(_catalogService.Load().Tables);

        Process.Start(
            new ProcessStartInfo
            {
                FileName = LexiconDescriptionsService.DescriptionsFile,
                UseShellExecute = true
            });
    }

    private void
    OpenValueLabelsFile_Click(
        object sender,
        RoutedEventArgs e)
    {
        // Make sure the file exists (and is seeded) before trying to open it.
        _valueLabelsService.Load();

        Process.Start(
            new ProcessStartInfo
            {
                FileName = TableValueLabelsService.ValueLabelsFile,
                UseShellExecute = true
            });
    }

    private void
    GenerateButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var joinTypeByTableId =
            _checkedOrder.ToDictionary(
                r => r.Table.Id,
                r => r.SelectedJoinType.Type,
                StringComparer.OrdinalIgnoreCase);

        var result =
            JoinComposer.Compose(
                _checkedOrder.Select(r => r.Table).ToList(),
                joinTypeByTableId);

        if (result.Error != null)
        {
            ErrorTextBlock.Text = result.Error;
            ErrorTextBlock.Visibility = Visibility.Visible;
            SqlOutputTextBox.Text = "";

            return;
        }

        ErrorTextBlock.Visibility = Visibility.Collapsed;
        SqlOutputTextBox.Text = result.Sql;
    }

    private void
    CopyButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(SqlOutputTextBox.Text))
        {
            Clipboard.SetText(SqlOutputTextBox.Text);
        }
    }
}
