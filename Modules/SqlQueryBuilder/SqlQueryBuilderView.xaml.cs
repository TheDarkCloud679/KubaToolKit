using KubaToolKit.Shared.Windows;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace KubaToolKit.Modules.SqlQueryBuilder;

public partial class SqlQueryBuilderView
    : UserControl
{
    private readonly QueryBrickCatalogService _catalogService = new();
    private List<BrickRowViewModel> _rows = new();

    public SqlQueryBuilderView()
    {
        InitializeComponent();

        LoadCatalog();
    }

    private void
    LoadCatalog()
    {
        var bricks = _catalogService.Load();

        _rows =
            bricks
                .Select(b => new BrickRowViewModel(b))
                .ToList();

        BricksItemsControl.ItemsSource = _rows;

        SqlOutputTextBox.Text = "";

        ErrorTextBlock.Visibility = Visibility.Collapsed;

        if (!string.IsNullOrWhiteSpace(_catalogService.LastError))
        {
            AppMessageBox.Show(
                $"Erreur de lecture de {QueryBrickCatalogService.CatalogFile} :\n\n{_catalogService.LastError}",
                "Catalogue de briques");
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
                FileName = QueryBrickCatalogService.CatalogFile,
                UseShellExecute = true
            });
    }

    private void
    GenerateButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var selectedRows =
            _rows
                .Where(r => r.IsSelected)
                .ToList();

        var selectedBricks =
            selectedRows
                .Select(r => r.Brick)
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
