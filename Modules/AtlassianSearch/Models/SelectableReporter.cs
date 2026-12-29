namespace KubaToolKit.Modules.AtlassianSearch.Models;

// One row in the "Exclude reporter(s)" checklist popup (ImportFromJiraWindow)
// -- a Jira display name plus whether it's currently checked for exclusion.
// Plain property, no INotifyPropertyChanged: nothing else needs to react
// live to one row's checkbox beyond what the Checked/Unchecked event
// handler already does (updating the button's own "(N)" count), and the
// value is simply read back when the search actually runs.
public class SelectableReporter
{
    public string Name { get; set; } = "";
    public bool IsExcluded { get; set; }
}
