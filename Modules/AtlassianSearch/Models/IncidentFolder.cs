namespace KubaToolKit.Modules.AtlassianSearch.Models;

// One node of the Incident Library's folder tree (IncidentFolderStorageService
// loads/saves the whole tree as a List<IncidentFolder> of root nodes). A
// folder exists here independently of whether any incident is filed into
// it yet -- unlike the flat label this replaced, you can create an empty
// folder (or a chain of empty subfolders) ahead of time and drag cards
// into it afterwards.
//
// An incident's own IncidentEntry.Folder holds the full path to whichever
// node it's filed under, built by joining each ancestor's Name with "/"
// (e.g. "Réseau/4G/Urgent") -- not an id, so renaming a folder means
// rewriting that prefix on every incident under it (and under its
// subfolders), handled by AtlassianSearchView rather than stored here.
public class IncidentFolder
{
    public string Name { get; set; } = "";
    public List<IncidentFolder> Children { get; set; } = new();
}
