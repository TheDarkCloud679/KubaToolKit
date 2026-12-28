using KubaToolKit.Modules.SqlQueryBuilder.Models;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace KubaToolKit.Modules.SqlQueryBuilder;

public partial class SqlQueryBuilderView
    : UserControl
{
    private readonly LexiconCatalogService _catalogService = new();
    private readonly TableValueLabelsService _valueLabelsService = new();

    // Display order for the themed sections -- any group name the catalog
    // doesn't list here (shouldn't happen) is appended at the end instead
    // of being silently dropped.
    private static readonly string[] GroupOrder =
        { "Topologie", "Gamme tarifaire", "Vente", "Client", "Validation", "Contrôle", "Commun" };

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

        var rows =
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

                    return new LexiconTableRowViewModel(t, columns);
                })
                .ToList();

        var rowsByGroup =
            rows
                .GroupBy(r => string.IsNullOrWhiteSpace(r.Table.Group) ? "Autres" : r.Table.Group)
                .ToDictionary(g => g.Key, g => g.ToList());

        var groups = new List<LexiconGroupViewModel>();

        foreach (var name in GroupOrder)
        {
            if (rowsByGroup.TryGetValue(name, out var groupRows))
            {
                groups.Add(new LexiconGroupViewModel(name, groupRows));

                rowsByGroup.Remove(name);
            }
        }

        // Anything left over is a group name GroupOrder doesn't know about --
        // still shown, just after the ones it does.
        foreach (var leftover in rowsByGroup)
        {
            groups.Add(new LexiconGroupViewModel(leftover.Key, leftover.Value));
        }

        TablesItemsControl.ItemsSource = groups;

        if (!string.IsNullOrWhiteSpace(_catalogService.LastError))
        {
            AppMessageBox.Show(
                $"Erreur de lecture de {LexiconCatalogService.CatalogFile} :\n\n{_catalogService.LastError}",
                "Lexique des tables");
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
}
