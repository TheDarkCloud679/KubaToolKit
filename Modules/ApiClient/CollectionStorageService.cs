using KubaToolKit.Modules.ApiClient.Models;
using KubaToolKit.Shared.Services;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KubaToolKit.Modules.ApiClient;

public class CollectionStorageService
{
    public static string RootFolder =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KubaToolKit",
            "ApiClient");

    public static string CollectionsFolder =>
        Path.Combine(RootFolder, "Collections");

    public static string EnvironmentsFolder =>
        Path.Combine(RootFolder, "Environments");

    public static string ValueLabelsFile =>
        Path.Combine(RootFolder, "ValueLabels.json");

    // Remembers which environment was selected in the dropdown, across app
    // restarts. Without this, the combo always fell back to "(No
    // Environment)" on every launch, and sending any request whose
    // URL/headers/body referenced a {{variable}} before re-picking the
    // right environment failed with a raw, confusing .NET exception.
    public static string LastEnvironmentFile =>
        Path.Combine(RootFolder, "LastEnvironment.txt");

    public void
    SaveLastEnvironmentName(
        string? name)
    {
        try
        {
            EnsureFoldersExist();

            File.WriteAllText(LastEnvironmentFile, name ?? "");
        }
        catch (Exception ex)
        {
            Logger.Error("CollectionStorageService: failed to save the last selected environment.", ex);
        }
    }

    public string?
    LoadLastEnvironmentName()
    {
        try
        {
            return File.Exists(LastEnvironmentFile)
                ? File.ReadAllText(LastEnvironmentFile).Trim()
                : null;
        }
        catch (Exception ex)
        {
            Logger.Error("CollectionStorageService: failed to load the last selected environment.", ex);

            return null;
        }
    }

    public void
    EnsureFoldersExist()
    {
        bool isFirstRun = !Directory.Exists(RootFolder);

        Directory.CreateDirectory(CollectionsFolder);
        Directory.CreateDirectory(EnvironmentsFolder);

        if (isFirstRun)
        {
            WriteReadme();
        }
    }

    private void
    WriteReadme()
    {
        try
        {
            File.WriteAllText(
                Path.Combine(RootFolder, "README.txt"),
                """
                KubaToolKit - API Client
                =========================

                This folder is not in the tool's git repo: your
                collections/environments stay local to this machine.

                Collections\   -> Postman "Collection v2.1" export
                                   (right-click a collection > Export)
                Environments\  -> Postman environment export
                                   (eye icon > ... > Export)

                Drop the exported .json files directly into these two
                folders, then click "Reload" (⟳) in the API Client tab.
                The {{key}} variables of a selected environment are
                substituted in the URL, headers, and body when sending.
                """);
        }
        catch
        {
        }
    }

    // Populated fresh by every LoadCollections() call -- a .json file that
    // couldn't be read as a Postman collection used to just vanish with no
    // feedback at all, which from the Collections folder's point of view
    // looks exactly like "I dropped a file in here and nothing happened".
    public List<string> LastCollectionLoadErrors { get; private set; } = new();

    // Same idea as LastCollectionLoadErrors, for a different silent
    // failure mode: two collection files with the same name (a sync
    // tool's conflict copy is the common cause) load as separate,
    // identical-looking trees, with no indication a change made on one
    // (default headers, auth...) doesn't apply to the other.
    public List<string> LastDuplicateCollectionWarnings { get; private set; } = new();

    // Same idea as LastCollectionLoadErrors, for LoadEnvironments below.
    public List<string> LastEnvironmentLoadErrors { get; private set; } = new();

    public List<CollectionNode>
    LoadCollections()
    {
        EnsureFoldersExist();

        var roots = new List<CollectionNode>();
        var errors = new List<string>();

        foreach (var file in Directory
                     .GetFiles(CollectionsFolder, "*.json")
                     .OrderBy(f => f))
        {
            try
            {
                var json = File.ReadAllText(file);

                var collection =
                    JsonSerializer.Deserialize<PostmanCollection>(json);

                if (collection == null)
                {
                    errors.Add($"{Path.GetFileName(file)}: empty or not a JSON object");

                    continue;
                }

                var root =
                    new CollectionNode
                    {
                        Name =
                            string.IsNullOrWhiteSpace(collection.Info?.Name)
                                ? Path.GetFileNameWithoutExtension(file)
                                : collection.Info!.Name,
                        IsRequest = false,
                        FilePath = file,
                        Auth = ParseAuth(collection.Auth),
                        DefaultHeaders = ParseHeaders(collection.DefaultHeaders)
                    };

                root.Children = BuildNodes(collection.Item, root);

                roots.Add(root);
            }
            // Deliberately broad: a locked file (a sync tool mid-write) or
            // a permissions error is just as much "this one file couldn't
            // be read" as bad JSON is, and letting either escape uncaught
            // here would abort the whole loop -- silently dropping every
            // collection after it alphabetically too, not just this one.
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        LastCollectionLoadErrors = errors;

        var duplicateWarnings = new List<string>();

        foreach (var group in roots.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() <= 1)
            {
                continue;
            }

            foreach (var root in group)
            {
                root.HasDuplicateName = true;
            }

            duplicateWarnings.Add(
                $"\"{group.Key}\" appears {group.Count()} times "
                + $"({string.Join(", ", group.Select(r => Path.GetFileName(r.FilePath)))})");
        }

        LastDuplicateCollectionWarnings = duplicateWarnings;

        return roots;
    }

    private ObservableCollection<CollectionNode>
    BuildNodes(
        List<PostmanItem>? items,
        CollectionNode parent)
    {
        var nodes = new ObservableCollection<CollectionNode>();

        if (items == null)
        {
            return nodes;
        }

        foreach (var item in items)
        {
            if (item.Request != null)
            {
                var body = item.Request.Body;

                var bodyMode =
                    body == null
                        ? "none"
                        : body.Mode switch
                        {
                            "urlencoded" => "urlencoded",
                            "formdata" => "formdata",
                            _ => "raw"
                        };

                var bodyFormData =
                    bodyMode switch
                    {
                        "urlencoded" =>
                            body?.UrlEncoded?
                                .Where(p => !p.Disabled)
                                .Select(p => new HeaderItem
                                {
                                    Enabled = true,
                                    Key = p.Key,
                                    Value = p.Value
                                })
                                .ToList()
                            ?? new List<HeaderItem>(),

                        "formdata" =>
                            body?.FormData?
                                .Where(p => !p.Disabled)
                                .Select(p => new HeaderItem
                                {
                                    Enabled = true,
                                    Key = p.Key,
                                    Value = p.Value
                                })
                                .ToList()
                            ?? new List<HeaderItem>(),

                        _ => new List<HeaderItem>()
                    };

                nodes.Add(
                    new CollectionNode
                    {
                        Name = item.Name,
                        IsRequest = true,
                        Method = item.Request.Method ?? "GET",
                        Url = ExtractUrl(item.Request.Url),
                        PathVariables = ExtractPathVariables(item.Request.Url),
                        Parent = parent,

                        Headers =
                            item.Request.Header?
                                .Where(h => !h.Disabled)
                                .Select(h => new HeaderItem
                                {
                                    Enabled = true,
                                    Key = h.Key,
                                    Value = h.Value
                                })
                                .ToList()
                            ?? new List<HeaderItem>(),

                        Body = body?.Raw ?? "",
                        BodyMode = bodyMode,
                        BodyFormData = bodyFormData,
                        IsFavorite = item.Request.Favorite == true,
                        Auth = ParseAuth(item.Request.Auth),

                        PostResponseExtractions =
                            item.Request.Extract?
                                .Select(h => new HeaderItem
                                {
                                    Enabled = !h.Disabled,
                                    Key = h.Key,
                                    Value = h.Value
                                })
                                .ToList()
                            ?? new List<HeaderItem>()
                    });
            }
            else if (item.Item != null)
            {
                var folder =
                    new CollectionNode
                    {
                        Name = item.Name,
                        IsRequest = false,
                        Parent = parent,
                        Auth = ParseAuth(item.Auth),
                        DefaultHeaders = ParseHeaders(item.DefaultHeaders)
                    };

                folder.Children = BuildNodes(item.Item, folder);

                nodes.Add(folder);
            }
        }

        return nodes;
    }

    private string
    ExtractUrl(
        JsonElement url)
    {
        if (url.ValueKind == JsonValueKind.String)
        {
            return url.GetString() ?? "";
        }

        if (url.ValueKind == JsonValueKind.Object
            && url.TryGetProperty("raw", out var raw))
        {
            return raw.GetString() ?? "";
        }

        return "";
    }

    // Postman stores a request's ":name" path segment values separately
    // from the raw URL string, in url.variable[] (only present when the
    // URL is the object form, not the plain-string form).
    private static List<HeaderItem>
    ExtractPathVariables(
        JsonElement url)
    {
        var result = new List<HeaderItem>();

        if (url.ValueKind != JsonValueKind.Object
            || !url.TryGetProperty("variable", out var variables)
            || variables.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var variable in variables.EnumerateArray())
        {
            var key =
                variable.TryGetProperty("key", out var keyElement)
                    ? keyElement.GetString() ?? ""
                    : "";

            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            var value =
                variable.TryGetProperty("value", out var valueElement)
                    && valueElement.ValueKind == JsonValueKind.String
                        ? valueElement.GetString() ?? ""
                        : "";

            result.Add(new HeaderItem { Enabled = true, Key = key, Value = value });
        }

        return result;
    }

    private static AuthConfig
    ParseAuth(
        PostmanAuth? auth)
    {
        if (auth == null)
        {
            return new AuthConfig { Type = AuthType.Inherit };
        }

        static string? Find(List<PostmanAuthAttribute>? attributes, string key) =>
            attributes?.FirstOrDefault(a => a.Key == key)?.Value;

        return auth.Type switch
        {
            "bearer" => new AuthConfig
            {
                Type = AuthType.Bearer,
                BearerToken = Find(auth.Bearer, "token") ?? ""
            },

            "basic" => new AuthConfig
            {
                Type = AuthType.Basic,
                Username = Find(auth.Basic, "username") ?? "",
                Password = Find(auth.Basic, "password") ?? ""
            },

            "apikey" => new AuthConfig
            {
                Type = AuthType.ApiKey,
                ApiKeyName = Find(auth.ApiKey, "key") ?? "",
                ApiKeyValue = Find(auth.ApiKey, "value") ?? ""
            },

            "noauth" => new AuthConfig { Type = AuthType.None },

            _ => new AuthConfig { Type = AuthType.Inherit }
        };
    }

    private static List<HeaderItem>
    ParseHeaders(
        List<PostmanHeader>? headers) =>
        headers?
            .Select(h => new HeaderItem { Enabled = !h.Disabled, Key = h.Key, Value = h.Value })
            .ToList()
        ?? new List<HeaderItem>();

    // Mirrors the request-parsing branch of BuildNodes, standalone (no
    // enclosing PostmanItem / Parent / IsFavorite) since the "Get Token"
    // request isn't part of any collection tree.
    private CollectionNode?
    ParseTokenRequest(
        PostmanRequest? request)
    {
        if (request == null)
        {
            return null;
        }

        var body = request.Body;

        var bodyMode =
            body == null
                ? "none"
                : body.Mode switch
                {
                    "urlencoded" => "urlencoded",
                    "formdata" => "formdata",
                    _ => "raw"
                };

        var bodyFormData =
            bodyMode switch
            {
                "urlencoded" =>
                    body?.UrlEncoded?
                        .Where(p => !p.Disabled)
                        .Select(p => new HeaderItem
                        {
                            Enabled = true,
                            Key = p.Key,
                            Value = p.Value
                        })
                        .ToList()
                    ?? new List<HeaderItem>(),

                "formdata" =>
                    body?.FormData?
                        .Where(p => !p.Disabled)
                        .Select(p => new HeaderItem
                        {
                            Enabled = true,
                            Key = p.Key,
                            Value = p.Value
                        })
                        .ToList()
                    ?? new List<HeaderItem>(),

                _ => new List<HeaderItem>()
            };

        return new CollectionNode
        {
            Name = "Token Request",
            IsRequest = true,
            Method = request.Method ?? "GET",
            Url = ExtractUrl(request.Url),

            Headers =
                request.Header?
                    .Where(h => !h.Disabled)
                    .Select(h => new HeaderItem
                    {
                        Enabled = true,
                        Key = h.Key,
                        Value = h.Value
                    })
                    .ToList()
                ?? new List<HeaderItem>(),

            Body = body?.Raw ?? "",
            BodyMode = bodyMode,
            BodyFormData = bodyFormData,
            Auth = ParseAuth(request.Auth),

            PostResponseExtractions =
                request.Extract?
                    .Select(h => new HeaderItem
                    {
                        Enabled = !h.Disabled,
                        Key = h.Key,
                        Value = h.Value
                    })
                    .ToList()
                ?? new List<HeaderItem>()
        };
    }

    // Reverse of ParseTokenRequest -- mirrors the request-building branch
    // of BuildItemArray, minus the favorite flag (not applicable here).
    private static JsonObject
    BuildTokenRequestNode(
        CollectionNode node)
    {
        var request =
            new JsonObject
            {
                ["method"] = node.Method,
                ["url"] = node.Url,

                ["header"] =
                    new JsonArray(
                        node.Headers
                            .Select(h => (JsonNode)new JsonObject
                            {
                                ["key"] = h.Key,
                                ["value"] = h.Value,
                                ["disabled"] = !h.Enabled
                            })
                            .ToArray())
            };

        var bodyNode = BuildBodyNode(node);

        if (bodyNode != null)
        {
            request["body"] = bodyNode;
        }

        var extractions =
            node.PostResponseExtractions
                .Where(h => !string.IsNullOrWhiteSpace(h.Key))
                .ToList();

        if (extractions.Count > 0)
        {
            request["_kubatoolkit_extract"] =
                new JsonArray(
                    extractions
                        .Select(h => (JsonNode)new JsonObject
                        {
                            ["key"] = h.Key,
                            ["value"] = h.Value,
                            ["disabled"] = !h.Enabled
                        })
                        .ToArray());
        }

        var authNode = BuildAuthNode(node.Auth);

        if (authNode != null)
        {
            request["auth"] = authNode;
        }

        return request;
    }

    public List<EnvironmentSet>
    LoadEnvironments()
    {
        EnsureFoldersExist();

        var environments = new List<EnvironmentSet>();
        var errors = new List<string>();

        foreach (var file in Directory
                     .GetFiles(EnvironmentsFolder, "*.json")
                     .OrderBy(f => f))
        {
            try
            {
                var json = File.ReadAllText(file);

                var env =
                    JsonSerializer.Deserialize<PostmanEnvironment>(json);

                if (env == null)
                {
                    continue;
                }

                environments.Add(
                    new EnvironmentSet
                    {
                        Name =
                            string.IsNullOrWhiteSpace(env.Name)
                                ? Path.GetFileNameWithoutExtension(file)
                                : env.Name,

                        FilePath = file,

                        Variables =
                            env.Values?
                                .Select(v => new HeaderItem
                                {
                                    Enabled = v.Enabled,
                                    Key = v.Key,
                                    Value = v.Value
                                })
                                .ToList()
                            ?? new List<HeaderItem>(),

                        TokenRequestConfig = ParseTokenRequest(env.TokenRequest)
                    });
            }
            // Same reasoning as LoadCollections above: broad on purpose,
            // and recorded instead of swallowed, so a bad environment file
            // fails exactly as visibly as a bad collection file does.
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        LastEnvironmentLoadErrors = errors;

        return environments;
    }

    public string? LastValueLabelsError { get; private set; }

    public Dictionary<string, Dictionary<string, string>>
    LoadValueLabels()
    {
        EnsureFoldersExist();

        LastValueLabelsError = null;

        if (!File.Exists(ValueLabelsFile))
        {
            try
            {
                File.WriteAllText(
                    ValueLabelsFile,
                    """
                    {
                      "_comment": "Maps technical codes to readable labels, shown in Cards view as 'Label (code)'. One entry per JSON field of the response (exact name as it appears in the JSON, e.g. providerCode), with the label to display for each observed code. This _comment key is ignored.",
                      "providerCode": {
                        "9": "Limoges"
                      },
                      "externalCode": {
                        "600": "Subscription"
                      }
                    }
                    """);
            }
            catch
            {
            }
        }

        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var json = File.ReadAllText(ValueLabelsFile);

            var documentOptions =
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                };

            if (JsonNode.Parse(json, documentOptions: documentOptions) is not JsonObject root)
            {
                LastValueLabelsError = "The file does not contain a valid JSON object.";

                return result;
            }

            foreach (var (field, node) in root)
            {
                if (node is not JsonObject codes)
                {
                    continue;
                }

                var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (var (code, value) in codes)
                {
                    if (value != null)
                    {
                        labels[code] = value.ToString();
                    }
                }

                result[field] = labels;
            }
        }
        catch (Exception ex)
        {
            LastValueLabelsError = ex.Message;

            Logger.Error("CollectionStorageService: failed to load ValueLabels.json.", ex);
        }

        return result;
    }

    // Brings in a colleague's labels from an exported config bundle
    // (ConfigExportService): a field this file doesn't have yet is added
    // whole, and within a field already here, only a code it doesn't
    // already have a label for is added -- an existing label, custom or
    // seeded, is never overwritten. Returns how many labels were actually
    // added, for the import summary.
    public int
    ImportValueLabels(
        IReadOnlyDictionary<string, Dictionary<string, string>> incoming)
    {
        if (incoming.Count == 0)
        {
            return 0;
        }

        LoadValueLabels();

        try
        {
            var documentOptions =
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

            if (JsonNode.Parse(File.ReadAllText(ValueLabelsFile), documentOptions: documentOptions) is not JsonObject root)
            {
                return 0;
            }

            var imported = 0;

            foreach (var (field, codes) in incoming)
            {
                if (field == "_comment")
                {
                    continue;
                }

                if (root[field] is not JsonObject existingCodes)
                {
                    existingCodes = new JsonObject();
                    root[field] = existingCodes;
                }

                foreach (var (code, label) in codes)
                {
                    if (existingCodes.ContainsKey(code))
                    {
                        continue;
                    }

                    existingCodes[code] = label;
                    imported++;
                }
            }

            if (imported > 0)
            {
                File.WriteAllText(ValueLabelsFile, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }

            return imported;
        }
        catch (Exception ex)
        {
            LastValueLabelsError = ex.Message;

            Logger.Error("CollectionStorageService: failed to import ValueLabels.json entries.", ex);

            return 0;
        }
    }

    public void
    SaveEnvironment(
        EnvironmentSet environment)
    {
        JsonObject root;

        if (File.Exists(environment.FilePath))
        {
            root =
                JsonNode.Parse(File.ReadAllText(environment.FilePath))
                    as JsonObject
                ?? new JsonObject();
        }
        else
        {
            root = new JsonObject();
        }

        root["name"] = environment.Name;

        var values = new JsonArray();

        foreach (var variable in environment.Variables)
        {
            if (string.IsNullOrWhiteSpace(variable.Key))
            {
                continue;
            }

            values.Add(
                new JsonObject
                {
                    ["key"] = variable.Key,
                    ["value"] = variable.Value,
                    ["enabled"] = variable.Enabled
                });
        }

        root["values"] = values;

        if (environment.TokenRequestConfig != null)
        {
            root["_kubatoolkit_token_request"] =
                BuildTokenRequestNode(environment.TokenRequestConfig);
        }
        else
        {
            root.Remove("_kubatoolkit_token_request");
        }

        File.WriteAllText(
            environment.FilePath,
            root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public string
    CreateCollection(
        string name)
    {
        EnsureFoldersExist();

        var fileName = MakeUniqueFileName(CollectionsFolder, SanitizeFileName(name));
        var filePath = Path.Combine(CollectionsFolder, fileName);

        var root =
            new JsonObject
            {
                ["info"] = new JsonObject
                {
                    ["name"] = name,
                    ["schema"] = "https://schema.getpostman.com/json/collection/v2.1.0/collection.json"
                },
                ["item"] = new JsonArray()
            };

        File.WriteAllText(
            filePath,
            root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        return filePath;
    }

    // "template" is an already-loaded environment (typically one of the
    // user's own existing "reference" environments, picked by name in
    // NewEnvironmentWindow) whose variable KEYS and Get Token request
    // SHAPE are copied -- never its values, which could be anyone's real
    // tokens/passwords. Null makes a blank environment.
    public EnvironmentSet
    CreateEnvironment(
        string name,
        EnvironmentSet? template)
    {
        EnsureFoldersExist();

        var fileName = MakeUniqueFileName(EnvironmentsFolder, SanitizeFileName(name));
        var filePath = Path.Combine(EnvironmentsFolder, fileName);

        var environment =
            new EnvironmentSet
            {
                Name = name,
                FilePath = filePath,
                Variables =
                    template?.Variables
                        .Select(v => new HeaderItem { Enabled = v.Enabled, Key = v.Key, Value = "" })
                        .ToList()
                    ?? new List<HeaderItem>(),
                TokenRequestConfig = template?.TokenRequestConfig?.Clone()
            };

        SaveEnvironment(environment);

        return environment;
    }

    // Unlike CreateEnvironment above, this copies the template's variable
    // VALUES too, not just their keys -- on purpose: this is for
    // environments whose values are shared infrastructure config (a base
    // URL that only differs by a region prefix, say), not per-user
    // secrets, and the whole point is ending up with that config already
    // filled in rather than blank. Each generated environment also gets
    // its own "profile" variable set to that profile's name, so a
    // {{profile}} placeholder anywhere in the template -- a variable
    // value, or the Get Token request's URL/body/headers -- resolves
    // per-environment through the normal {{var}} substitution, with no
    // templating logic needed here.
    //
    // "baseName" is separate from the template's own Name on purpose: the
    // template is typically one specific environment picked for its
    // variable shape (e.g. "Grand Est Prod KubAPI"), which reads wrong
    // once applied to every profile -- naming the result "{profile} --
    // {baseName}", profile first, keeps the one thing that actually
    // varies visible even in a narrow dropdown, instead of buried behind
    // a long, now-inaccurate shared prefix.
    //
    // Re-running this after editing the template updates the previously
    // generated environment (matched by the same "{profile} -- {baseName}"
    // name) in place instead of piling up "(2)", "(3)"... copies.
    public List<EnvironmentSet>
    CreateEnvironmentsPerProfile(
        EnvironmentSet template,
        string baseName,
        IReadOnlyList<string> profiles,
        IReadOnlyList<EnvironmentSet> existingEnvironments)
    {
        EnsureFoldersExist();

        var result = new List<EnvironmentSet>();

        foreach (var profile in profiles)
        {
            var name = $"{profile} — {baseName}";

            var variables =
                template.Variables
                    .Select(v => new HeaderItem { Enabled = v.Enabled, Key = v.Key, Value = v.Value })
                    .ToList();

            var profileVariable =
                variables.FirstOrDefault(v =>
                    string.Equals(v.Key, "profile", StringComparison.OrdinalIgnoreCase));

            if (profileVariable != null)
            {
                profileVariable.Value = profile;
            }
            else
            {
                variables.Add(new HeaderItem { Enabled = true, Key = "profile", Value = profile });
            }

            var existing =
                existingEnvironments.FirstOrDefault(env =>
                    string.Equals(env.Name, name, StringComparison.OrdinalIgnoreCase));

            EnvironmentSet environment;

            if (existing != null)
            {
                existing.Variables = variables;
                existing.TokenRequestConfig = template.TokenRequestConfig?.Clone();

                environment = existing;
            }
            else
            {
                var fileName = MakeUniqueFileName(EnvironmentsFolder, SanitizeFileName(name));

                environment =
                    new EnvironmentSet
                    {
                        Name = name,
                        FilePath = Path.Combine(EnvironmentsFolder, fileName),
                        Variables = variables,
                        TokenRequestConfig = template.TokenRequestConfig?.Clone()
                    };
            }

            SaveEnvironment(environment);

            result.Add(environment);
        }

        return result;
    }

    // Moved into a Backup subfolder rather than actually deleted -- once
    // Collections live in a folder several colleagues can write to,
    // anyone's accidental (or not) delete would otherwise be
    // unrecoverable for everyone else too.
    public void
    DeleteCollectionFile(
        string filePath) =>
        BackupHelper.MoveToBackup(filePath);

    public void
    SaveCollection(
        CollectionNode root)
    {
        if (string.IsNullOrEmpty(root.FilePath))
        {
            throw new InvalidOperationException(
                "This collection is not associated with any file.");
        }

        JsonObject fileRoot;

        if (File.Exists(root.FilePath))
        {
            fileRoot =
                JsonNode.Parse(File.ReadAllText(root.FilePath))
                    as JsonObject
                ?? new JsonObject();
        }
        else
        {
            fileRoot = new JsonObject();
        }

        var info = fileRoot["info"] as JsonObject ?? new JsonObject();

        info["name"] = root.Name;

        info["schema"] ??=
            "https://schema.getpostman.com/json/collection/v2.1.0/collection.json";

        fileRoot["info"] = info;
        fileRoot["item"] = BuildItemArray(root.Children);

        var authNode = BuildAuthNode(root.Auth);

        if (authNode != null)
        {
            fileRoot["auth"] = authNode;
        }
        else
        {
            fileRoot.Remove("auth");
        }

        if (root.DefaultHeaders.Count > 0)
        {
            fileRoot["_kubatoolkit_default_headers"] = BuildHeaderArray(root.DefaultHeaders);
        }
        else
        {
            fileRoot.Remove("_kubatoolkit_default_headers");
        }

        File.WriteAllText(
            root.FilePath,
            fileRoot.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private static JsonArray
    BuildItemArray(
        IEnumerable<CollectionNode> nodes)
    {
        var array = new JsonArray();

        foreach (var node in nodes)
        {
            if (node.IsFavoritesFolder)
            {
                continue;
            }

            if (node.IsRequest)
            {
                var request =
                    new JsonObject
                    {
                        ["method"] = node.Method,
                        ["url"] = BuildUrlNode(node),

                        ["header"] =
                            new JsonArray(
                                node.Headers
                                    .Select(h => (JsonNode)new JsonObject
                                    {
                                        ["key"] = h.Key,
                                        ["value"] = h.Value,
                                        ["disabled"] = !h.Enabled
                                    })
                                    .ToArray())
                    };

                var bodyNode = BuildBodyNode(node);

                if (bodyNode != null)
                {
                    request["body"] = bodyNode;
                }

                if (node.IsFavorite)
                {
                    request["_kubatoolkit_favorite"] = true;
                }

                var extractions =
                    node.PostResponseExtractions
                        .Where(h => !string.IsNullOrWhiteSpace(h.Key))
                        .ToList();

                if (extractions.Count > 0)
                {
                    request["_kubatoolkit_extract"] =
                        new JsonArray(
                            extractions
                                .Select(h => (JsonNode)new JsonObject
                                {
                                    ["key"] = h.Key,
                                    ["value"] = h.Value,
                                    ["disabled"] = !h.Enabled
                                })
                                .ToArray());
                }

                var requestAuthNode = BuildAuthNode(node.Auth);

                if (requestAuthNode != null)
                {
                    request["auth"] = requestAuthNode;
                }

                array.Add(
                    new JsonObject
                    {
                        ["name"] = node.Name,
                        ["request"] = request
                    });
            }
            else
            {
                var folderObject =
                    new JsonObject
                    {
                        ["name"] = node.Name,
                        ["item"] = BuildItemArray(node.Children)
                    };

                var folderAuthNode = BuildAuthNode(node.Auth);

                if (folderAuthNode != null)
                {
                    folderObject["auth"] = folderAuthNode;
                }

                if (node.DefaultHeaders.Count > 0)
                {
                    folderObject["_kubatoolkit_default_headers"] = BuildHeaderArray(node.DefaultHeaders);
                }

                array.Add(folderObject);
            }
        }

        return array;
    }

    // A plain string when there's nothing to round-trip beyond the raw
    // URL; the Postman object form (raw + variable[]) only when there are
    // path variable values to preserve, so a collection without any stays
    // exactly as simple as it was.
    private static JsonNode
    BuildUrlNode(
        CollectionNode node)
    {
        if (node.PathVariables.Count == 0)
        {
            return node.Url;
        }

        return new JsonObject
        {
            ["raw"] = node.Url,
            ["variable"] =
                new JsonArray(
                    node.PathVariables
                        .Where(p => !string.IsNullOrWhiteSpace(p.Key))
                        .Select(p => (JsonNode)new JsonObject
                        {
                            ["key"] = p.Key,
                            ["value"] = p.Value
                        })
                        .ToArray())
        };
    }

    private static JsonArray
    BuildHeaderArray(
        List<HeaderItem> headers) =>
        new(
            headers
                .Select(h => (JsonNode)new JsonObject
                {
                    ["key"] = h.Key,
                    ["value"] = h.Value,
                    ["disabled"] = !h.Enabled
                })
                .ToArray());

    private static JsonObject?
    BuildAuthNode(
        AuthConfig auth)
    {
        return auth.Type switch
        {
            AuthType.None => new JsonObject { ["type"] = "noauth" },

            AuthType.Bearer => new JsonObject
            {
                ["type"] = "bearer",
                ["bearer"] = new JsonArray(
                    new JsonObject { ["key"] = "token", ["value"] = auth.BearerToken, ["type"] = "string" })
            },

            AuthType.Basic => new JsonObject
            {
                ["type"] = "basic",
                ["basic"] = new JsonArray(
                    new JsonObject { ["key"] = "username", ["value"] = auth.Username, ["type"] = "string" },
                    new JsonObject { ["key"] = "password", ["value"] = auth.Password, ["type"] = "string" })
            },

            AuthType.ApiKey => new JsonObject
            {
                ["type"] = "apikey",
                ["apikey"] = new JsonArray(
                    new JsonObject { ["key"] = "key", ["value"] = auth.ApiKeyName, ["type"] = "string" },
                    new JsonObject { ["key"] = "value", ["value"] = auth.ApiKeyValue, ["type"] = "string" })
            },

            _ => null
        };
    }

    private static JsonObject?
    BuildBodyNode(
        CollectionNode node)
    {
        switch (node.BodyMode)
        {
            case "urlencoded":

                return new JsonObject
                {
                    ["mode"] = "urlencoded",
                    ["urlencoded"] =
                        new JsonArray(
                            node.BodyFormData
                                .Select(f => (JsonNode)new JsonObject
                                {
                                    ["key"] = f.Key,
                                    ["value"] = f.Value,
                                    ["disabled"] = !f.Enabled
                                })
                                .ToArray())
                };

            case "formdata":

                return new JsonObject
                {
                    ["mode"] = "formdata",
                    ["formdata"] =
                        new JsonArray(
                            node.BodyFormData
                                .Select(f => (JsonNode)new JsonObject
                                {
                                    ["key"] = f.Key,
                                    ["value"] = f.Value,
                                    ["disabled"] = !f.Enabled
                                })
                                .ToArray())
                };

            case "raw" when !string.IsNullOrEmpty(node.Body):

                return new JsonObject
                {
                    ["mode"] = "raw",
                    ["raw"] = node.Body
                };

            default:

                return null;
        }
    }

    private static string
    SanitizeFileName(
        string name)
    {
        var invalid = Path.GetInvalidFileNameChars();

        var cleaned =
            new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray())
                .Trim();

        return string.IsNullOrWhiteSpace(cleaned) ? "collection" : cleaned;
    }

    private static string
    MakeUniqueFileName(
        string folder,
        string baseName)
    {
        var fileName = $"{baseName}.json";
        var counter = 1;

        while (File.Exists(Path.Combine(folder, fileName)))
        {
            fileName = $"{baseName} ({++counter}).json";
        }

        return fileName;
    }
}
