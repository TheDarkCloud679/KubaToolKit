using KubaToolKit.Modules.ApiClient;
using KubaToolKit.Modules.ApiClient.Models;
using KubaToolKit.Modules.AtlassianSearch;
using KubaToolKit.Modules.ProjectInfo;
using KubaToolKit.Modules.SqlQueryBuilder;
using KubaToolKit.Modules.Wiki;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Shared.ConfigExport;

// Bundles the API Client (collections + environments, including variable
// values), the Atlassian-adjacent modules (Wiki, Incident Library,
// non-personal Atlassian settings), every project's files folder
// (Config/ProjectFiles/{key}, including anything dropped in by hand), and
// every hand- or app-edited labels file across the app (Architecture's
// card/arrow/panel labels and dragged edge overrides, Table Viewer's and
// API Client's value labels, Interpreter's config field descriptions, SQL
// Builder's lexicon titles/descriptions) into one JSON file a colleague can
// import in one shot, or as a backup.
// The exported file contains real secrets (environment variable values
// can hold API keys, tokens, passwords; a project's files folder can hold
// whatever sensitive content someone put there, e.g. a FileZilla key
// file) -- it's on the person doing the export/import to handle that
// file as carefully as the credentials it carries.
public class ConfigExportService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new() { WriteIndented = true };

    public ConfigExportBundle
    BuildBundle()
    {
        var bundle =
            new ConfigExportBundle
            {
                ExportedAtUtc = DateTime.UtcNow.ToString("O"),
                ExportedByAppVersion =
                    Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? ""
            };

        CollectCollections(bundle);
        CollectEnvironments(bundle);
        CollectAtlassianSettings(bundle);
        CollectWiki(bundle);
        CollectIncidents(bundle);
        CollectProjectFolders(bundle);
        CollectArchitectureLabels(bundle);
        CollectArchitectureEdgeOverrides(bundle);
        CollectTableValueLabels(bundle);
        CollectApiClientValueLabels(bundle);
        CollectConfigFieldDescriptions(bundle);
        CollectLexiconDescriptions(bundle);

        return bundle;
    }

    public void
    Export(
        ConfigExportBundle bundle,
        string filePath) =>
        File.WriteAllText(filePath, JsonSerializer.Serialize(bundle, SerializerOptions));

    // shouldOverwriteCollection is asked once per collection name already
    // present locally -- true overwrites that collection's file with the
    // imported one, false skips importing it. Left null (the default),
    // every such collision is skipped, same as Environments/Wiki/
    // Incidents below already do. Kept as a callback rather than a
    // message box call here so this service stays UI-agnostic; the
    // actual prompting lives in ConfigExportWindow.
    public ConfigImportSummary
    Import(
        string filePath,
        Func<string, bool>? shouldOverwriteCollection = null)
    {
        var bundle =
            JsonSerializer.Deserialize<ConfigExportBundle>(File.ReadAllText(filePath), SerializerOptions)
            ?? throw new InvalidOperationException("This file doesn't look like a KubaToolKit export.");

        var summary = new ConfigImportSummary();

        ImportCollections(bundle, summary, shouldOverwriteCollection);
        ImportEnvironments(bundle, summary);
        ImportAtlassianSettings(bundle, summary);
        ImportWiki(bundle, summary);
        ImportIncidents(bundle, summary);
        ImportProjectFolders(bundle, summary);
        ImportArchitectureLabels(bundle, summary);
        ImportArchitectureEdgeOverrides(bundle, summary);
        ImportTableValueLabels(bundle, summary);
        ImportApiClientValueLabels(bundle, summary);
        ImportConfigFieldDescriptions(bundle, summary);
        ImportLexiconDescriptions(bundle, summary);

        return summary;
    }

    // --- Collect -------------------------------------------------------

    private static void
    CollectCollections(
        ConfigExportBundle bundle)
    {
        var folder = CollectionStorageService.CollectionsFolder;

        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                bundle.Collections.Add(
                    new ExportedJsonFile
                    {
                        FileName = Path.GetFileName(file),
                        Content = JsonNode.Parse(File.ReadAllText(file))
                    });
            }
            catch (Exception ex)
            {
                Logger.Error($"ConfigExportService: failed to read collection '{file}'.", ex);
            }
        }
    }

    private static void
    CollectEnvironments(
        ConfigExportBundle bundle)
    {
        var folder = CollectionStorageService.EnvironmentsFolder;

        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                var env = JsonSerializer.Deserialize<PostmanEnvironment>(File.ReadAllText(file));

                if (env == null)
                {
                    continue;
                }

                bundle.Environments.Add(
                    new ExportedJsonFile
                    {
                        FileName = Path.GetFileName(file),
                        Content = JsonSerializer.SerializeToNode(env)
                    });
            }
            catch (Exception ex)
            {
                Logger.Error($"ConfigExportService: failed to read environment '{file}'.", ex);
            }
        }
    }

    private static void
    CollectAtlassianSettings(
        ConfigExportBundle bundle)
    {
        var settings = new AtlassianSettingsService().Load();

        bundle.AtlassianBaseUrl = settings.BaseUrl;
        bundle.AtlassianFavoriteConfluenceSpaceKeys = settings.FavoriteConfluenceSpaceKeys.ToList();
        bundle.AtlassianSavedJiraStatsFilters = settings.SavedJiraStatsFilters.ToList();
    }

    private static void
    CollectWiki(
        ConfigExportBundle bundle)
    {
        var library = new WikiService().LoadLibrary();

        bundle.WikiSections = library.Sections;

        var imagesFolder = WikiService.GetImagesFolderPath();

        foreach (var fileName in library.Sections.SelectMany(s => s.ImageFileNames).Distinct())
        {
            var path = Path.Combine(imagesFolder, fileName);

            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                bundle.WikiImagesBase64[fileName] = Convert.ToBase64String(File.ReadAllBytes(path));
            }
            catch (Exception ex)
            {
                Logger.Error($"ConfigExportService: failed to read wiki image '{path}'.", ex);
            }
        }
    }

    private static void
    CollectIncidents(
        ConfigExportBundle bundle) =>
        bundle.Incidents = new IncidentLibraryStorageService().LoadIncidents();

    private static void
    CollectArchitectureLabels(
        ConfigExportBundle bundle) =>
        bundle.ArchitectureLabels = new ArchitectureCardLabelsService().Load();

    private static void
    CollectArchitectureEdgeOverrides(
        ConfigExportBundle bundle) =>
        bundle.ArchitectureEdgeOverrides = new ArchitectureEdgeOverridesService().Load();

    private static void
    CollectTableValueLabels(
        ConfigExportBundle bundle) =>
        bundle.TableValueLabels = new TableValueLabelsService().Load();

    private static void
    CollectApiClientValueLabels(
        ConfigExportBundle bundle) =>
        bundle.ApiClientValueLabels = new CollectionStorageService().LoadValueLabels();

    private static void
    CollectConfigFieldDescriptions(
        ConfigExportBundle bundle) =>
        bundle.ConfigFieldDescriptions = new ConfigFieldDescriptionsService().Load();

    private static void
    CollectLexiconDescriptions(
        ConfigExportBundle bundle)
    {
        var tables = new LexiconCatalogService().Load().Tables;

        bundle.LexiconDescriptions = new LexiconDescriptionsService().Load(tables);
    }

    private static void
    CollectProjectFolders(
        ConfigExportBundle bundle)
    {
        var root = ProjectInfoService.GetProjectFilesRootPath();

        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var projectDir in Directory.GetDirectories(root))
        {
            var folder = new ExportedProjectFolder { FolderName = Path.GetFileName(projectDir) };

            foreach (var file in Directory.GetFiles(projectDir, "*", SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(projectDir, file).Replace('\\', '/');

                try
                {
                    folder.FilesBase64[relativePath] = Convert.ToBase64String(File.ReadAllBytes(file));
                }
                catch (Exception ex)
                {
                    Logger.Error($"ConfigExportService: failed to read project file '{file}'.", ex);
                }
            }

            if (folder.FilesBase64.Count > 0)
            {
                bundle.ProjectFolders.Add(folder);
            }
        }
    }

    // --- Import ----------------------------------------------------------
    //
    // Every import step below only adds: nothing here ever overwrites or
    // deletes a file, a saved filter, or a wiki page that already exists
    // locally, mirroring how IncidentLibraryStorageService.ImportLibrary
    // already behaves (name collisions get a " (2)" suffix, never a
    // silent overwrite).

    private static void
    ImportCollections(
        ConfigExportBundle bundle,
        ConfigImportSummary summary,
        Func<string, bool>? shouldOverwriteCollection)
    {
        if (bundle.Collections.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(CollectionStorageService.CollectionsFolder);

        var existingByName = GetExistingCollectionPathsByName();

        foreach (var file in bundle.Collections)
        {
            if (file.Content == null)
            {
                continue;
            }

            var name = file.Content["info"]?["name"]?.GetValue<string>();

            // A name collision used to always get a " (2)" file alongside
            // the existing one -- harmless on disk, but the two now show
            // up as one duplicate-named collection in the tree (the same
            // warning a sync-tool conflict copy triggers), which is what
            // actually read as an "error" on import. Asking per name
            // instead lets it genuinely replace the existing one when
            // that's what's wanted.
            if (!string.IsNullOrWhiteSpace(name)
                && existingByName.TryGetValue(name, out var existingPath))
            {
                if (shouldOverwriteCollection?.Invoke(name) != true)
                {
                    summary.CollectionsSkippedExisting++;
                    continue;
                }

                File.WriteAllText(existingPath, file.Content.ToJsonString(SerializerOptions));

                summary.CollectionsOverwritten++;

                continue;
            }

            var path = MakeUniqueFilePath(CollectionStorageService.CollectionsFolder, file.FileName);

            File.WriteAllText(path, file.Content.ToJsonString(SerializerOptions));

            summary.CollectionsImported++;
        }
    }

    private static Dictionary<string, string>
    GetExistingCollectionPathsByName()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var folder = CollectionStorageService.CollectionsFolder;

        if (!Directory.Exists(folder))
        {
            return result;
        }

        foreach (var file in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                var name = JsonNode.Parse(File.ReadAllText(file))?["info"]?["name"]?.GetValue<string>();

                if (!string.IsNullOrWhiteSpace(name))
                {
                    result[name] = file;
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"ConfigExportService: failed to read existing collection '{file}'.", ex);
            }
        }

        return result;
    }

    private static void
    ImportEnvironments(
        ConfigExportBundle bundle,
        ConfigImportSummary summary)
    {
        if (bundle.Environments.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(CollectionStorageService.EnvironmentsFolder);

        var existingEnvironments = GetExistingEnvironments();

        foreach (var file in bundle.Environments)
        {
            if (file.Content == null)
            {
                continue;
            }

            var name =
                file.Content["name"]?.GetValue<string>()
                ?? Path.GetFileNameWithoutExtension(file.FileName);

            if (existingEnvironments.TryGetValue(name, out var existing))
            {
                // A same-named environment already here with at least one
                // value filled in is left alone -- a colleague may have
                // their own real values set up, which this shouldn't
                // silently replace. One with every value still blank is
                // just an empty placeholder, so the imported values fill
                // it in instead of being skipped as if nothing changed.
                if (existing.HasAnyValue)
                {
                    summary.EnvironmentsSkippedExisting++;
                    continue;
                }

                File.WriteAllText(existing.Path, file.Content.ToJsonString(SerializerOptions));

                summary.EnvironmentsOverwritten++;

                continue;
            }

            var path = MakeUniqueFilePath(CollectionStorageService.EnvironmentsFolder, file.FileName);

            File.WriteAllText(path, file.Content.ToJsonString(SerializerOptions));

            summary.EnvironmentsImported++;
        }
    }

    private static Dictionary<string, (string Path, bool HasAnyValue)>
    GetExistingEnvironments()
    {
        var environments =
            new Dictionary<string, (string Path, bool HasAnyValue)>(StringComparer.OrdinalIgnoreCase);

        var folder = CollectionStorageService.EnvironmentsFolder;

        if (!Directory.Exists(folder))
        {
            return environments;
        }

        foreach (var file in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                var env = JsonSerializer.Deserialize<PostmanEnvironment>(File.ReadAllText(file));

                if (env != null && !string.IsNullOrWhiteSpace(env.Name))
                {
                    var hasAnyValue =
                        env.Values?.Any(v => !string.IsNullOrWhiteSpace(v.Value)) == true;

                    environments[env.Name] = (file, hasAnyValue);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"ConfigExportService: failed to read existing environment '{file}'.", ex);
            }
        }

        return environments;
    }

    private static void
    ImportAtlassianSettings(
        ConfigExportBundle bundle,
        ConfigImportSummary summary)
    {
        var service = new AtlassianSettingsService();
        var settings = service.Load();
        var changed = false;

        if (string.IsNullOrWhiteSpace(settings.BaseUrl) && !string.IsNullOrWhiteSpace(bundle.AtlassianBaseUrl))
        {
            settings.BaseUrl = bundle.AtlassianBaseUrl;
            summary.AtlassianBaseUrlApplied = true;
            changed = true;
        }

        foreach (var key in bundle.AtlassianFavoriteConfluenceSpaceKeys)
        {
            if (settings.FavoriteConfluenceSpaceKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            settings.FavoriteConfluenceSpaceKeys.Add(key);
            summary.AtlassianFavoritesAdded++;
            changed = true;
        }

        foreach (var filter in bundle.AtlassianSavedJiraStatsFilters)
        {
            if (settings.SavedJiraStatsFilters.Any(f => f.Name == filter.Name))
            {
                continue;
            }

            settings.SavedJiraStatsFilters.Add(filter);
            summary.AtlassianFiltersAdded++;
            changed = true;
        }

        if (changed)
        {
            service.Save(settings);
        }
    }

    private static void
    ImportWiki(
        ConfigExportBundle bundle,
        ConfigImportSummary summary)
    {
        if (bundle.WikiSections.Count == 0)
        {
            return;
        }

        var wikiService = new WikiService();
        var library = wikiService.LoadLibrary();

        var existingKeys =
            new HashSet<(string Folder, string Name)>(
                library.Sections.Select(s => (s.Folder, s.Name)));

        var imagesFolder = WikiService.EnsureImagesFolder();

        foreach (var section in bundle.WikiSections)
        {
            if (existingKeys.Contains((section.Folder, section.Name)))
            {
                summary.WikiSectionsSkippedDuplicate++;
                continue;
            }

            for (var i = 0; i < section.ImageFileNames.Count; i++)
            {
                var copied = CopyWikiImageFromBundle(bundle, section.ImageFileNames[i], imagesFolder);

                if (copied == null)
                {
                    continue;
                }

                section.ImageFileNames[i] = copied;
                summary.WikiImagesCopied++;
            }

            library.Sections.Add(section);
            summary.WikiSectionsImported++;
        }

        if (summary.WikiSectionsImported > 0)
        {
            wikiService.SaveLibrary(library);
        }
    }

    // Always copies through a fresh temp file and WikiService's own
    // collision-safe naming, rather than trusting a same-named file
    // already in the images folder to be the same image -- two unrelated
    // wikis can easily both have a "diagram.png".
    private static string?
    CopyWikiImageFromBundle(
        ConfigExportBundle bundle,
        string originalFileName,
        string imagesFolder)
    {
        if (!bundle.WikiImagesBase64.TryGetValue(originalFileName, out var base64))
        {
            return null;
        }

        var tempPath =
            Path.Combine(
                Path.GetTempPath(),
                $"kubatoolkit-import-{Guid.NewGuid():N}{Path.GetExtension(originalFileName)}");

        try
        {
            File.WriteAllBytes(tempPath, Convert.FromBase64String(base64));

            return WikiService.CopyImageWithUniqueName(tempPath, imagesFolder);
        }
        catch (Exception ex)
        {
            Logger.Error($"ConfigExportService: failed to import wiki image '{originalFileName}'.", ex);

            return null;
        }
        finally
        {
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
                // Best effort -- a leftover temp file isn't worth failing the import over.
            }
        }
    }

    private static void
    ImportIncidents(
        ConfigExportBundle bundle,
        ConfigImportSummary summary)
    {
        if (bundle.Incidents.Count == 0)
        {
            return;
        }

        // Reuses IncidentLibraryStorageService's own Export/Import file
        // format and collision-safe renaming instead of re-implementing
        // it here -- a temp file is the cheapest way to hand it the same
        // JSON-array-of-IncidentEntry shape it already expects.
        var tempPath =
            Path.Combine(Path.GetTempPath(), $"kubatoolkit-import-incidents-{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(bundle.Incidents, SerializerOptions));

            summary.IncidentsImported = new IncidentLibraryStorageService().ImportLibrary(tempPath);
        }
        finally
        {
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
                // Best effort -- a leftover temp file isn't worth failing the import over.
            }
        }
    }

    // Never overwrites an existing file -- a project folder is arbitrary,
    // hand-dropped content, so there's no sensible way to tell "safe to
    // replace" apart from "this is the config someone's actively using".
    private static void
    ImportProjectFolders(
        ConfigExportBundle bundle,
        ConfigImportSummary summary)
    {
        if (bundle.ProjectFolders.Count == 0)
        {
            return;
        }

        var root = ProjectInfoService.GetProjectFilesRootPath();

        Directory.CreateDirectory(root);

        foreach (var folder in bundle.ProjectFolders)
        {
            // Path.GetFileName strips any directory component a crafted
            // import file might smuggle in here (e.g. "../../Windows"),
            // so this only ever creates a direct child of root.
            var folderName = Path.GetFileName(folder.FolderName.Trim());

            if (string.IsNullOrWhiteSpace(folderName))
            {
                continue;
            }

            var projectDir = Path.Combine(root, folderName);
            var projectDirFull = Path.GetFullPath(projectDir) + Path.DirectorySeparatorChar;

            Directory.CreateDirectory(projectDir);

            foreach (var (relativePath, base64) in folder.FilesBase64)
            {
                try
                {
                    var destPath = Path.GetFullPath(Path.Combine(projectDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));

                    // Rejects a relative path that escapes the project
                    // folder (e.g. "../../some-other-file") -- this is
                    // untrusted content from an import file someone else
                    // may have built.
                    if (!destPath.StartsWith(projectDirFull, StringComparison.OrdinalIgnoreCase))
                    {
                        Logger.Error($"ConfigExportService: skipped project file outside its folder: '{relativePath}'.");

                        continue;
                    }

                    if (File.Exists(destPath))
                    {
                        summary.ProjectFilesSkippedExisting++;

                        continue;
                    }

                    var destDir = Path.GetDirectoryName(destPath);

                    if (!string.IsNullOrEmpty(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.WriteAllBytes(destPath, Convert.FromBase64String(base64));

                    summary.ProjectFilesImported++;
                }
                catch (Exception ex)
                {
                    Logger.Error($"ConfigExportService: failed to import project file '{relativePath}' (folder '{folderName}').", ex);
                }
            }
        }
    }

    private static void
    ImportArchitectureLabels(
        ConfigExportBundle bundle,
        ConfigImportSummary summary) =>
        summary.ArchitectureLabelsImported = new ArchitectureCardLabelsService().ImportEntries(bundle.ArchitectureLabels);

    private static void
    ImportArchitectureEdgeOverrides(
        ConfigExportBundle bundle,
        ConfigImportSummary summary) =>
        summary.ArchitectureEdgeOverridesImported =
            new ArchitectureEdgeOverridesService().ImportEntries(bundle.ArchitectureEdgeOverrides);

    private static void
    ImportTableValueLabels(
        ConfigExportBundle bundle,
        ConfigImportSummary summary) =>
        summary.TableValueLabelsImported = new TableValueLabelsService().ImportEntries(bundle.TableValueLabels);

    private static void
    ImportApiClientValueLabels(
        ConfigExportBundle bundle,
        ConfigImportSummary summary) =>
        summary.ApiClientValueLabelsImported =
            new CollectionStorageService().ImportValueLabels(bundle.ApiClientValueLabels);

    private static void
    ImportConfigFieldDescriptions(
        ConfigExportBundle bundle,
        ConfigImportSummary summary) =>
        summary.ConfigFieldDescriptionsImported =
            new ConfigFieldDescriptionsService().ImportEntries(bundle.ConfigFieldDescriptions);

    private static void
    ImportLexiconDescriptions(
        ConfigExportBundle bundle,
        ConfigImportSummary summary) =>
        summary.LexiconDescriptionsImported =
            new LexiconDescriptionsService().ImportEntries(bundle.LexiconDescriptions);

    private static string
    MakeUniqueFilePath(
        string folder,
        string preferredFileName)
    {
        var baseName = Path.GetFileNameWithoutExtension(preferredFileName);
        var extension = Path.GetExtension(preferredFileName);

        if (string.IsNullOrEmpty(extension))
        {
            extension = ".json";
        }

        var fileName = baseName + extension;
        var counter = 1;

        while (File.Exists(Path.Combine(folder, fileName)))
        {
            fileName = $"{baseName} ({++counter}){extension}";
        }

        return Path.Combine(folder, fileName);
    }
}
