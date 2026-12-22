using KubaToolKit.Shared.ConfigExport;
using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Windows;

namespace KubaToolKit.Shell;

public partial class ConfigExportWindow
    : Window
{
    private readonly ConfigExportService _service = new();

    // The views that show this imported data (Atlassian Library, API
    // Client collections/environments...) were already constructed at app
    // startup and loaded their own in-memory copy once -- importing here
    // writes straight to disk underneath them, so without this, a colleague
    // doing a fresh import would see nothing change until they restarted
    // the app. MainWindow checks this after the dialog closes and reloads
    // the affected views from disk.
    public bool ImportedSomething { get; private set; }

    public ConfigExportWindow()
    {
        InitializeComponent();
    }

    private void
    ExportButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog =
            new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON files (*.json)|*.json",
                FileName = $"KubaToolKit export {DateTime.Now:yyyy-MM-dd}.json"
            };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var bundle = _service.BuildBundle();

            _service.Export(bundle, dialog.FileName);

            AppMessageBox.Show(
                $"Exported {bundle.Collections.Count} collection(s), {bundle.Environments.Count} environment(s), "
                + $"{bundle.WikiSections.Count} wiki page(s), {bundle.Incidents.Count} incident(s), and "
                + $"{bundle.ArchitectureLabels.Count} Architecture label(s) "
                + $"to \"{dialog.FileName}\".",
                "Export configuration");
        }
        catch (Exception ex)
        {
            Logger.Error("ConfigExportWindow: export failed.", ex);

            AppMessageBox.Show(ex.Message, "Export error");
        }
    }

    private void
    ImportButton_Click(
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
            var summary = _service.Import(dialog.FileName, ConfirmOverwriteCollection);

            ImportedSomething = true;

            AppMessageBox.Show(summary.ToDisplayText(), "Import configuration");
        }
        catch (Exception ex)
        {
            Logger.Error("ConfigExportWindow: import failed.", ex);

            AppMessageBox.Show(ex.Message, "Import error");
        }
    }

    private static bool
    ConfirmOverwriteCollection(
        string name) =>
        AppMessageBox.Show(
            $"A collection named \"{name}\" already exists here. Overwrite it with the imported version?",
            "Collection already exists",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question)
        == MessageBoxResult.Yes;
}
