using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Windows;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace KubaToolKit.Modules.SqlQueryBuilder;

public partial class SqlQueryBuilderView
    : UserControl
{
    private readonly QueryBrickCatalogService _catalogService = new();
    private List<DataTypeDefinition> _dataTypes = new();
    private List<BrickRowViewModel> _allRows = new();
    private List<BrickRowViewModel> _visibleRows = new();

    public SqlQueryBuilderView()
    {
        InitializeComponent();

        LoadCatalog();
    }

    private void
    LoadCatalog()
    {
        var catalog = _catalogService.Load();

        _dataTypes = catalog.DataTypes;

        _allRows =
            catalog.Bricks
                .Select(b => new BrickRowViewModel(b))
                .ToList();

        DataTypeCombo.SelectionChanged -= DataTypeCombo_SelectionChanged;

        DataTypeCombo.ItemsSource = catalog.DataTypes;
        DataTypeCombo.DisplayMemberPath = nameof(DataTypeDefinition.Label);
        DataTypeCombo.SelectedValuePath = nameof(DataTypeDefinition.Id);
        DataTypeCombo.SelectedIndex = catalog.DataTypes.Count > 0 ? 0 : -1;

        DataTypeCombo.SelectionChanged += DataTypeCombo_SelectionChanged;

        ShowBricksForSelectedDataType();

        if (!string.IsNullOrWhiteSpace(_catalogService.LastError))
        {
            AppMessageBox.Show(
                $"Erreur de lecture de {QueryBrickCatalogService.CatalogFile} :\n\n{_catalogService.LastError}",
                "Catalogue de briques");
        }
        else if (_catalogService.UnmappedBrickNames.Count > 0)
        {
            AppMessageBox.Show(
                "Ces briques n'ont pas de \u00ab type de donn\u00e9es \u00bb reconnu et ne s'affichent donc dans "
                + "aucun filtre -- ajoutez un champ \"dataType\" (controle, session, vente ou validation) "
                + "\u00e0 chacune dans le fichier des briques :\n\n"
                + string.Join("\n", _catalogService.UnmappedBrickNames.Select(n => $"\u2022 {n}")),
                "Catalogue de briques");
        }
    }

    private void
    DataTypeCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e) =>
        ShowBricksForSelectedDataType();

    // Switching data type always starts filter selection fresh -- bricks
    // hidden by the switch shouldn't silently stay selected and leak into
    // the next generated query.
    private void
    ShowBricksForSelectedDataType()
    {
        foreach (var row in _allRows)
        {
            row.IsSelected = false;
        }

        var selectedDataType = DataTypeCombo.SelectedValue as string;

        _visibleRows =
            _allRows
                .Where(r => string.Equals(r.DataType, selectedDataType, StringComparison.OrdinalIgnoreCase))
                .ToList();

        CuratedBricksItemsControl.ItemsSource = _visibleRows.Where(r => !r.IsGenerated).ToList();
        ColumnBricksItemsControl.ItemsSource = _visibleRows.Where(r => r.IsGenerated).ToList();

        SqlOutputTextBox.Text = "";

        ErrorTextBlock.Visibility = Visibility.Collapsed;
    }

    // "Toute la table" bypasses every filter -- the list underneath stays
    // visible but disabled so it's clear it isn't being applied, rather than
    // clearing selections the user might still want after unchecking it.
    private void
    SelectAllCheckBox_CheckedChanged(
        object sender,
        RoutedEventArgs e)
    {
        var selectAll = SelectAllCheckBox.IsChecked == true;

        FiltresHintTextBlock.IsEnabled = !selectAll;
        FiltresScrollViewer.IsEnabled = !selectAll;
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
                FileName = QueryBrickCatalogService.CatalogFile,
                UseShellExecute = true
            });
    }

    private void
    GenerateButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (SelectAllCheckBox.IsChecked == true)
        {
            var selectedDataTypeId = DataTypeCombo.SelectedValue as string;

            var dataType =
                _dataTypes.FirstOrDefault(
                    d => string.Equals(d.Id, selectedDataTypeId, StringComparison.OrdinalIgnoreCase));

            if (dataType == null)
            {
                ErrorTextBlock.Text = "Sélectionnez un type de données.";
                ErrorTextBlock.Visibility = Visibility.Visible;
                SqlOutputTextBox.Text = "";

                return;
            }

            ErrorTextBlock.Visibility = Visibility.Collapsed;
            SqlOutputTextBox.Text = SqlQueryComposer.ComposeSelectAll(dataType.Table, dataType.Alias);

            return;
        }

        var selectedRows =
            _visibleRows
                .Where(r => r.IsSelected)
                .ToList();

        foreach (var row in selectedRows)
        {
            if (row.HasOptions && row.SelectedOption == null)
            {
                ErrorTextBlock.Text = $"La brique \u00ab {row.Name} \u00bb a besoin d'une option s\u00e9lectionn\u00e9e.";
                ErrorTextBlock.Visibility = Visibility.Visible;
                SqlOutputTextBox.Text = "";

                return;
            }
        }

        // An options-picker brick resolves to one of a few fully-fixed
        // conditions (its own Condition/Parameters, if any, are never used)
        // -- swap in whichever one is currently selected before composing.
        var selectedBricks =
            selectedRows
                .Select(r =>
                    r.HasOptions
                        ? new QueryBrickDefinition
                          {
                              Id = r.Brick.Id,
                              Name = r.Brick.Name,
                              DataType = r.Brick.DataType,
                              Table = r.Brick.Table,
                              Alias = r.Brick.Alias,
                              Join = r.Brick.Join,
                              Condition = r.SelectedOption!.Condition
                          }
                        : r.Brick)
                .ToList();

        var parameterValues =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in selectedRows)
        {
            foreach (var input in row.ParameterInputs)
            {
                parameterValues[input.Parameter.Name] = input.Value;
            }
        }

        var result =
            SqlQueryComposer.Compose(
                selectedBricks,
                parameterValues);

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
