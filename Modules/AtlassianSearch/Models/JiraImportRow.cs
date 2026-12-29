using System.ComponentModel;

namespace KubaToolKit.Modules.AtlassianSearch.Models;

// One row in the "Import from Jira" preview grid (ImportFromJiraWindow) --
// wraps a JiraSearchResult with the checkbox state and whether it's
// already represented in the Incident Library (by Jira key, across every
// incident, not just whichever one was selected when the import was
// opened), so an already-imported ticket still shows up but can't be
// picked again and double the entry.
public class JiraImportRow
    : INotifyPropertyChanged
{
    public JiraSearchResult Result { get; set; } = null!;
    public bool AlreadyInLibrary { get; set; }

    // Parsed once when the row is built, same "don't re-parse on every
    // render" reasoning as AttachLinkWindow's own DateRaw handling.
    public string DisplayDate { get; set; } = "";

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;

            OnPropertyChanged(nameof(IsSelected));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
