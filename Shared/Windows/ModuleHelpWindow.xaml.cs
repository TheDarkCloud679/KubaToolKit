using System.Linq;
using System.Windows;

namespace KubaToolKit.Shared.Windows;

// A "?" help popup for a module: a short summary plus a handful of
// definition cards (section heading, then term-pill + description rows).
// Same owner-resolution pattern as AppMessageBox, so it centers on
// whichever window is actually active instead of always the main window.
public partial class ModuleHelpWindow
    : Window
{
    private ModuleHelpWindow(
        ModuleHelpContent content)
    {
        InitializeComponent();

        ModuleNameText.Text = content.ModuleName;
        SummaryText.Text = content.Summary;
        SectionsItemsControl.ItemsSource = content.Sections;
    }

    public static void
    ShowHelp(
        ModuleHelpContent content)
    {
        var owner =
            Application.Current?.Windows
                .OfType<Window>()
                .FirstOrDefault(w => w.IsActive)
            ?? Application.Current?.MainWindow;

        var window = new ModuleHelpWindow(content);

        if (owner != null
            && owner.IsLoaded
            && owner != window)
        {
            window.Owner = owner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        window.ShowDialog();
    }

    private void
    GotItButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        Close();
    }
}
