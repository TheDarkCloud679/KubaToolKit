using KubaToolKit.Shared.Services;
using System.IO;
using System.Windows;

namespace KubaToolKit.Modules.Interpreter.Stats;

public partial class StatSettingsWindow
    : Window
{
    private readonly StatSettingsService _settingsService = new();

    public StatSettingsWindow()
    {
        InitializeComponent();

        var settings = _settingsService.Load();

        RootPathTextBox.Text = settings.DefinitionsRootPath;

        foreach (var item in ConfigCombo.Items)
        {
            if (item is System.Windows.Controls.ComboBoxItem { Content: string content } && content == settings.Config)
            {
                ConfigCombo.SelectedItem = item;
            }
        }

        ConfigCombo.SelectedItem ??= ConfigCombo.Items[0];
    }

    private void
    BrowseRootPath_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog =
            new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose VisuStat's root config file",
                Filter = "XML config (*.xml)|*.xml|All files (*.*)|*.*"
            };

        if (File.Exists(RootPathTextBox.Text))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(RootPathTextBox.Text);
        }

        if (dialog.ShowDialog(this) == true)
        {
            RootPathTextBox.Text = dialog.FileName;
        }
    }

    private void
    CancelButton_Click(
        object sender,
        RoutedEventArgs e) =>
        Close();

    private void
    SaveButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var config = (ConfigCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content as string ?? "EMB";

        _settingsService.Save(
            new StatSettings
            {
                DefinitionsRootPath = RootPathTextBox.Text.Trim(),
                Config = config
            });

        Close();
    }
}
