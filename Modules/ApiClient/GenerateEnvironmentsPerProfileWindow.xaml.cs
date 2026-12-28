using Amazon.Runtime.CredentialManagement;
using KubaToolKit.Modules.ApiClient.Models;
using KubaToolKit.Shared.Windows;
using System.Windows;

namespace KubaToolKit.Modules.ApiClient;

public partial class GenerateEnvironmentsPerProfileWindow
    : Window
{
    private readonly CollectionStorageService _storage;
    private readonly List<EnvironmentSet> _existingEnvironments;

    public List<EnvironmentSet> CreatedOrUpdatedEnvironments { get; } = new();

    public GenerateEnvironmentsPerProfileWindow(
        CollectionStorageService storage,
        List<EnvironmentSet> existingEnvironments)
    {
        InitializeComponent();

        _storage = storage;
        _existingEnvironments = existingEnvironments;

        TemplateCombo.ItemsSource = existingEnvironments;

        if (existingEnvironments.Count > 0)
        {
            TemplateCombo.SelectedIndex = 0;
        }

        // Same source MainWindow.LoadProfiles() reads from -- this window
        // doesn't otherwise know about AWS profiles at all, so it reads
        // them itself rather than needing them threaded in.
        var profiles =
            new CredentialProfileStoreChain()
                .ListProfiles()
                .Select(p => p.Name)
                .Where(name => name != "default")
                .OrderBy(name => name)
                .ToList();

        ProfilesList.ItemsSource = profiles;
    }

    private void
    GenerateButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (TemplateCombo.SelectedItem is not EnvironmentSet template)
        {
            AppMessageBox.Show(
                "Pick a template environment first.",
                "Generate per profile");

            return;
        }

        var baseName = BaseNameTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(baseName))
        {
            AppMessageBox.Show(
                "Enter a base name first.",
                "Generate per profile");

            return;
        }

        if (ProfilesList.ItemsSource is not List<string> profiles
            || profiles.Count == 0)
        {
            AppMessageBox.Show(
                "No AWS profile found (besides \"default\"). Configure one first.",
                "Generate per profile");

            return;
        }

        CreatedOrUpdatedEnvironments.AddRange(
            _storage.CreateEnvironmentsPerProfile(
                template,
                baseName,
                profiles,
                _existingEnvironments));

        DialogResult = true;
        Close();
    }

    private void
    CancelButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
