using KubaToolKit.Modules.AtlassianSearch.Models;
using KubaToolKit.Shared.Services;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KubaToolKit.Modules.AtlassianSearch;

/// Read-only search against Atlassian Cloud (Jira + Confluence share the
/// same site/credentials, per how this instance is set up). Built against
/// the documented Cloud REST API, but -- like the FileZilla export -- it
/// couldn't be exercised against a real tenant from this environment, so
/// field paths are read defensively (falling back to blank rather than
/// throwing) in case a real response shape differs in some corner.
public class AtlassianService
{
    private static readonly HttpClient Client = new();

    // A standard Jira issue key: one or more letters, then a dash, then
    // digits (e.g. "CUST-193325"). Used by SearchJira to tell "find this
    // specific ticket" apart from an ordinary keyword search.
    private static readonly Regex JiraIssueKeyPattern =
        new(@"^[A-Za-z][A-Za-z0-9]*-\d+$", RegexOptions.Compiled);

    // Just the number part of a ticket ("191216"), without the project
    // prefix -- how people usually remember/paste a ticket reference.
    private static readonly Regex NumericQueryPattern =
        new(@"^\d+$", RegexOptions.Compiled);

    private static AuthenticationHeaderValue
    BuildAuthHeader(
        AtlassianSettings settings)
    {
        var raw = $"{settings.Email}:{settings.ApiToken}";

        return new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)));
    }

    private static string
    EscapeForQuery(
        string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    public async Task<(bool Success, string Message)>
    TestConnection(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = settings.BaseUrl.TrimEnd('/');

            using var request =
                new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/rest/api/3/myself");

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return (false, $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(body);

            var displayName =
                doc.RootElement.TryGetProperty("displayName", out var nameEl)
                    ? nameEl.GetString()
                    : null;

            return (true, string.IsNullOrWhiteSpace(displayName) ? "Connected." : $"Connected as {displayName}.");
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: connection test failed.", ex);

            return (false, ex.Message);
        }
    }

    // Actions taken from the issue viewer (status/assignee changes,
    // comments) happen as whichever account owns the configured API
    // token -- shown there so that's never ambiguous. Best-effort: blank
    // on failure rather than throwing, same reasoning as the dropdown
    // option fetches below.
    public async Task<string>
    GetCurrentJiraUserDisplayName(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = settings.BaseUrl.TrimEnd('/');

            using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/rest/api/3/myself");

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return "";
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(body);

            return TryGetString(doc.RootElement, "displayName") ?? "";
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: failed to load current user.", ex);

            return "";
        }
    }

    // Filter dropdown options. Each is best-effort: if a call fails (a
    // permission restriction, an endpoint not available on some site
    // configuration...) it comes back empty rather than throwing, so a
    // dropdown just falls back to "type your own" instead of blocking
    // search entirely.
    public async Task<List<NameValue>>
    GetConfluenceSpaces(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');
        var results = new List<NameValue>();

        try
        {
            const int PageSize = 100;
            var start = 0;

            // A site can easily have more spaces than fit on one page --
            // without paging through all of them, a space further down the
            // (unspecified) ordering would never show up in the dropdown
            // at all, default or not.
            while (true)
            {
                var items =
                    await GetJsonArray(
                        settings,
                        $"{baseUrl}/wiki/rest/api/space?start={start}&limit={PageSize}&type=global",
                        cancellationToken);

                foreach (var item in items)
                {
                    var key = TryGetString(item, "key");

                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    results.Add(new NameValue(key, TryGetString(item, "name") ?? key));
                }

                if (items.Count < PageSize)
                {
                    break;
                }

                start += PageSize;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: failed to load Confluence spaces.", ex);
        }

        return results
            .OrderBy(r => r.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // "Groups" = the space's top-level pages (what shows as the root
    // entries of the page tree in Confluence's own sidebar): the direct
    // children of the space's homepage. Falls back to pages with no
    // parent at all if the space has no homepage (or the call fails),
    // since that's the closest equivalent.
    public async Task<List<NameValue>>
    GetConfluenceSpaceGroups(
        AtlassianSettings settings,
        string spaceKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(spaceKey))
        {
            return new List<NameValue>();
        }

        var baseUrl = settings.BaseUrl.TrimEnd('/');

        try
        {
            var spaceElements =
                await GetJsonArray(
                    settings,
                    $"{baseUrl}/wiki/rest/api/space?spaceKey={Uri.EscapeDataString(spaceKey)}&expand=homepage",
                    cancellationToken);

            var homepageId =
                spaceElements.Count > 0
                    ? TryGetString(spaceElements[0], "homepage", "id")
                    : null;

            if (!string.IsNullOrWhiteSpace(homepageId))
            {
                var children = await GetConfluenceChildPages(settings, homepageId, cancellationToken);

                if (children.Count > 0)
                {
                    return children;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load the homepage for space '{spaceKey}'.", ex);
        }

        // No homepage, or it has no children: fall back to pages that have
        // no parent page of their own anywhere in the space.
        return await GetNameValueList(
            settings,
            $"{baseUrl}/wiki/rest/api/content?spaceKey={Uri.EscapeDataString(spaceKey)}&type=page&expand=ancestors&limit=250",
            "results",
            el => TryGetString(el, "id"),
            el => TryGetString(el, "title"),
            cancellationToken,
            swallowErrors: true,
            include: el =>
                el.TryGetProperty("ancestors", out var ancestorsEl)
                && ancestorsEl.ValueKind == JsonValueKind.Array
                && ancestorsEl.GetArrayLength() == 0);
    }

    public async Task<List<NameValue>>
    GetConfluenceChildPages(
        AtlassianSettings settings,
        string parentPageId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(parentPageId))
        {
            return new List<NameValue>();
        }

        var baseUrl = settings.BaseUrl.TrimEnd('/');

        return await GetNameValueList(
            settings,
            $"{baseUrl}/wiki/rest/api/content/{parentPageId}/child/page?limit=250",
            "results",
            el => TryGetString(el, "id"),
            el => TryGetString(el, "title"),
            cancellationToken,
            swallowErrors: true);
    }

    public async Task<List<NameValue>>
    GetJiraProjects(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');
        var results = new List<NameValue>();

        try
        {
            const int PageSize = 100;
            var startAt = 0;

            // Same reasoning as Confluence spaces: an org can have more
            // projects than fit on one page, so this pages through all of
            // them instead of silently truncating.
            while (true)
            {
                using var request =
                    new HttpRequestMessage(
                        HttpMethod.Get,
                        $"{baseUrl}/rest/api/3/project/search?startAt={startAt}&maxResults={PageSize}");

                request.Headers.Authorization = BuildAuthHeader(settings);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                using var response = await Client.SendAsync(request, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
                }

                using var doc = JsonDocument.Parse(body);

                if (!doc.RootElement.TryGetProperty("values", out var valuesEl)
                    || valuesEl.ValueKind != JsonValueKind.Array)
                {
                    break;
                }

                var pageCount = 0;

                foreach (var item in valuesEl.EnumerateArray())
                {
                    pageCount++;

                    var key = TryGetString(item, "key");

                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    results.Add(new NameValue(key, TryGetString(item, "name") ?? key));
                }

                // Default to stopping unless the response explicitly says
                // there's more -- an unrecognized/missing field is safer
                // treated as "last page" than looped on indefinitely.
                var isLast = true;

                if (doc.RootElement.TryGetProperty("isLast", out var isLastEl)
                    && isLastEl.ValueKind == JsonValueKind.False)
                {
                    isLast = false;
                }

                if (isLast || pageCount < PageSize)
                {
                    break;
                }

                startAt += PageSize;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: failed to load Jira projects.", ex);
        }

        return results
            .OrderBy(r => r.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<List<NameValue>>
    GetJiraPriorities(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        return await GetNameValueListFromArray(
            settings,
            $"{baseUrl}/rest/api/3/priority",
            el => TryGetString(el, "name"),
            cancellationToken);
    }

    // Same endpoint as GetJiraPriorities, but keeping the API's own
    // ordering instead of alphabetizing it -- needed to evaluate a ">"/"<"
    // priority filter client-side when browsing a queue (Jira's REST API
    // for that has no filter params of its own, so plain JQL comparison
    // isn't available there the way it is for a normal search).
    public async Task<List<string>>
    GetJiraPriorityRankOrder(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        try
        {
            var items = await GetJsonArray(settings, $"{baseUrl}/rest/api/3/priority", cancellationToken);

            return items
                .Select(el => TryGetString(el, "name"))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!)
                .ToList();
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load priority order from {baseUrl}.", ex);

            return new List<string>();
        }
    }

    public async Task<List<NameValue>>
    GetJiraStatuses(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        return await GetNameValueListFromArray(
            settings,
            $"{baseUrl}/rest/api/3/status",
            el => TryGetString(el, "name"),
            cancellationToken);
    }

    // Every issue type the site has, across every project (e.g. Incident,
    // Demande de service, Événement, Bug...) -- same site-wide, unscoped
    // listing as GetJiraStatuses/GetJiraPriorities above, used by the
    // Import window's "Type" filter.
    public async Task<List<NameValue>>
    GetJiraIssueTypes(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        return await GetNameValueListFromArray(
            settings,
            $"{baseUrl}/rest/api/3/issuetype",
            el => TryGetString(el, "name"),
            cancellationToken);
    }

    // Status names/workflows are entirely custom per site (and often per
    // project), so there's no name to color mapping that would hold up --
    // but every status, however it's named, is required to belong to one
    // of Jira's three built-in categories ("new"/"indeterminate"/"done"),
    // which is what the status color coding keys off instead.
    public async Task<Dictionary<string, string>>
    GetJiraStatusCategories(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        try
        {
            var items = await GetJsonArray(settings, $"{baseUrl}/rest/api/3/status", cancellationToken);

            var categoriesByStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                var name = TryGetString(item, "name");
                var categoryKey = TryGetString(item, "statusCategory", "key");

                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(categoryKey))
                {
                    categoriesByStatus[name] = categoryKey;
                }
            }

            return categoriesByStatus;
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load status categories from {baseUrl}.", ex);

            return new Dictionary<string, string>();
        }
    }

    // Jira Cloud has no single "list everyone" endpoint that's both
    // complete and privacy-compliant -- /users/search is the closest
    // thing, paged through in full (same reasoning/shape as
    // GetJiraProjects/GetConfluenceSpaces above: a site can easily have
    // more users than fit on one page, and a dedicated account that
    // happens to sort past the first one -- e.g. an automation account a
    // colleague wants to exclude as a reporter -- would otherwise never
    // show up here at all, not even as "there but unlisted").
    public async Task<List<NameValue>>
    GetJiraUsers(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        const int PageSize = 200;
        var users = new List<JsonElement>();

        try
        {
            var startAt = 0;

            while (true)
            {
                var page =
                    await GetJsonArray(
                        settings,
                        $"{baseUrl}/rest/api/3/users/search?startAt={startAt}&maxResults={PageSize}",
                        cancellationToken);

                users.AddRange(page);

                if (page.Count < PageSize)
                {
                    break;
                }

                startAt += PageSize;
            }
        }
        catch (Exception ex)
        {
            // Falls through with whatever pages were already collected --
            // a failure partway through shouldn't throw away the earlier
            // ones, and callers (ImportFromJiraWindow's Project/Status
            // combos included) shouldn't have their own, unrelated lookups
            // fail just because this one hit trouble on some later page.
            Logger.Error("AtlassianService: failed to load Jira users.", ex);
        }

        var names =
            users
                .Where(el =>
                    (TryGetString(el, "accountType") ?? "atlassian") == "atlassian"
                    && !string.IsNullOrWhiteSpace(TryGetString(el, "displayName")))
                .Select(el => TryGetString(el, "displayName")!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        // /users/search's coverage can be scoped enough (permissions,
        // pagination, site configuration) to leave out the very account
        // making the request -- added back in explicitly so "filter by
        // myself" is never silently impossible.
        var currentUser = await GetCurrentJiraUserDisplayName(settings, cancellationToken);

        if (!string.IsNullOrWhiteSpace(currentUser)
            && !names.Any(n => string.Equals(n, currentUser, StringComparison.OrdinalIgnoreCase)))
        {
            names.Add(currentUser);
        }

        return names
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(name => new NameValue(name, name))
            .ToList();
    }

    private async Task<List<JsonElement>>
    GetJsonArray(
        AtlassianSettings settings,
        string url,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        var root = doc.RootElement;

        var arrayElement =
            root.ValueKind == JsonValueKind.Array
                ? root
                : root.TryGetProperty("values", out var valuesEl) ? valuesEl
                : root.TryGetProperty("results", out var resultsEl) ? resultsEl
                : default;

        if (arrayElement.ValueKind != JsonValueKind.Array)
        {
            return new List<JsonElement>();
        }

        // Cloned: the JsonDocument (and the elements it owns) is disposed
        // when this method returns, so callers need their own copies.
        return arrayElement.EnumerateArray().Select(el => el.Clone()).ToList();
    }

    private async Task<List<NameValue>>
    GetNameValueListFromArray(
        AtlassianSettings settings,
        string url,
        Func<JsonElement, string?> getName,
        CancellationToken cancellationToken)
    {
        try
        {
            var items = await GetJsonArray(settings, url, cancellationToken);

            return items
                .Select(getName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Select(name => new NameValue(name!, name!))
                .ToList();
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load options from {url}.", ex);

            return new List<NameValue>();
        }
    }

    private async Task<List<NameValue>>
    GetNameValueList(
        AtlassianSettings settings,
        string url,
        string arrayProperty,
        Func<JsonElement, string?> getValue,
        Func<JsonElement, string?> getDisplay,
        CancellationToken cancellationToken,
        bool swallowErrors = false,
        Func<JsonElement, bool>? include = null)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
            }

            using var doc = JsonDocument.Parse(body);

            if (!doc.RootElement.TryGetProperty(arrayProperty, out var arrayEl)
                || arrayEl.ValueKind != JsonValueKind.Array)
            {
                return new List<NameValue>();
            }

            var results = new List<NameValue>();

            foreach (var item in arrayEl.EnumerateArray())
            {
                if (include != null && !include(item))
                {
                    continue;
                }

                var value = getValue(item);
                var display = getDisplay(item);

                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                results.Add(new NameValue(value, string.IsNullOrWhiteSpace(display) ? value : display));
            }

            return results
                .OrderBy(r => r.Display, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            if (!swallowErrors)
            {
                Logger.Error($"AtlassianService: failed to load options from {url}.", ex);
            }

            return new List<NameValue>();
        }
    }

    public async Task<List<ConfluenceSearchResult>>
    SearchConfluence(
        AtlassianSettings settings,
        string query,
        IReadOnlyList<string> spaceKeys,
        string? ancestorId,
        CancellationToken cancellationToken = default)
    {
        var hasQuery = !string.IsNullOrWhiteSpace(query);

        // "text" already covers the title (per Atlassian's own CQL
        // reference), and OR'ing in a separate "title ~" clause turned out
        // to make pages vanish entirely once an "ancestor" filter was also
        // in play -- some parenthesized-OR-plus-ancestor combination the
        // query planner doesn't handle the way a flat AND chain does. Kept
        // simple; the client-side sort below still surfaces title matches
        // first among whatever comes back.
        //
        // The trailing "*" turns this into a prefix/wildcard match instead
        // of CQL's default fuzzy (edit-distance-limited) match -- without
        // it, a short fragment like "err" simply doesn't match a longer
        // word like "erreur" (that's an edit distance of 3, past Lucene's
        // usual fuzzy cutoff of 2), even though it obviously should as a
        // prefix.
        var cql =
            hasQuery
                ? $"text ~ \"{EscapeForQuery(query)}*\" and type in (page, blogpost)"
                : "type in (page, blogpost)";

        if (spaceKeys.Count == 1)
        {
            cql += $" and space = \"{EscapeForQuery(spaceKeys[0])}\"";
        }
        else if (spaceKeys.Count > 1)
        {
            var quoted = string.Join(", ", spaceKeys.Select(k => $"\"{EscapeForQuery(k)}\""));

            cql += $" and space in ({quoted})";
        }

        // Restricts to a group/page/article and its descendants. The
        // selected one might itself be a leaf -- an "article" with no
        // children of its own rather than an actual category -- and
        // "ancestor" alone only ever matches descendants, never the node
        // itself, which silently returned zero results for that case.
        // "id =" covers picking the leaf directly; "ancestor =" still
        // covers it turning out to have children after all.
        if (!string.IsNullOrWhiteSpace(ancestorId))
        {
            cql += $" and (id = {EscapeForQuery(ancestorId)} or ancestor = {EscapeForQuery(ancestorId)})";
        }

        // With no search text, there's nothing to rank by relevance --
        // fall back to the most recently added pages instead of an
        // unordered dump of the whole space.
        if (!hasQuery)
        {
            cql += " order by created desc";
        }

        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url =
            $"{baseUrl}/wiki/rest/api/search"
            + $"?cql={Uri.EscapeDataString(cql)}"
            + $"&limit={(hasQuery ? 50 : 10)}"
            + "&excerpt=highlight";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Confluence search failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        var results = new List<ConfluenceSearchResult>();

        if (!doc.RootElement.TryGetProperty("results", out var resultsEl)
            || resultsEl.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var item in resultsEl.EnumerateArray())
        {
            var id = TryGetString(item, "content", "id") ?? "";

            var title =
                TryGetString(item, "title")
                ?? TryGetString(item, "content", "title")
                ?? "(untitled)";

            var space =
                TryGetString(item, "resultGlobalContainer", "title")
                ?? TryGetString(item, "content", "space", "key")
                ?? "";

            var excerpt =
                TryGetString(item, "excerpt")
                ?? "";

            var relativeUrl =
                TryGetString(item, "url")
                ?? TryGetString(item, "content", "_links", "webui")
                ?? "";

            var lastModified =
                TryGetString(item, "lastModified")
                ?? TryGetString(item, "friendlyLastModified")
                ?? "";

            results.Add(
                new ConfluenceSearchResult
                {
                    Id = id,
                    // Confluence's search API returns title/excerpt as
                    // HTML-entity-escaped text (e.g. "d&#39;obtenir").
                    Title = System.Net.WebUtility.HtmlDecode(title),
                    Space = space,
                    Excerpt = System.Net.WebUtility.HtmlDecode(StripMarkup(excerpt)),
                    Url = string.IsNullOrWhiteSpace(relativeUrl) ? "" : $"{baseUrl}/wiki{relativeUrl}",
                    LastModifiedDisplay = lastModified
                });
        }

        // Stable sort (ties keep Confluence's own relevance order) so an
        // obvious title match always leads, instead of wherever the body-
        // relevance score happened to place it.
        return
            hasQuery
                ? results.OrderByDescending(r => r.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList()
                : results;
    }

    public async Task<ConfluencePageContent>
    GetConfluencePageContent(
        AtlassianSettings settings,
        string pageId,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url = $"{baseUrl}/wiki/rest/api/content/{Uri.EscapeDataString(pageId)}?expand=body.view";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Failed to load Confluence page: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        var html = TryGetString(doc.RootElement, "body", "view", "value") ?? "";

        return new ConfluencePageContent
        {
            Title = TryGetString(doc.RootElement, "title") ?? "",
            Html = await InlineImages(settings, html, new Uri($"{baseUrl}/wiki/"), cancellationToken)
        };
    }

    // The WPF WebBrowser control used to display this HTML can't attach
    // our API token to its own image/attachment requests, so those would
    // otherwise just show up broken -- fetched here with the same auth as
    // everything else and swapped in as data: URIs instead. Best-effort:
    // a failed or oversized image is left as its original (broken) src
    // rather than failing the whole page load. baseUri resolves any
    // relative src (Confluence's are typically site-relative; Jira's
    // rendered description usually already has absolute ones, which
    // Uri.TryCreate leaves untouched either way).
    private async Task<string>
    InlineImages(
        AtlassianSettings settings,
        string html,
        Uri baseUri,
        CancellationToken cancellationToken)
    {
        const int maxImages = 40;
        const long maxImageBytes = 5 * 1024 * 1024;

        // Bounded rather than firing all of them via Task.WhenAll at once --
        // there's no documented Atlassian rate limit for plain authenticated
        // GETs to check against, so this still fetches well ahead of one at
        // a time while not bursting a full 40 concurrent requests at once.
        const int maxConcurrentFetches = 8;

        var sources =
            System.Text.RegularExpressions.Regex.Matches(html, "src=\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value)
                .Where(src => !src.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .Take(maxImages)
                .ToList();

        using var throttle = new SemaphoreSlim(maxConcurrentFetches);

        var fetchTasks =
            sources
                .Select(async src =>
                {
                    await throttle.WaitAsync(cancellationToken);

                    try
                    {
                        return await FetchInlineImage(
                            settings,
                            src,
                            baseUri,
                            maxImageBytes,
                            cancellationToken);
                    }
                    finally
                    {
                        throttle.Release();
                    }
                })
                .ToList();

        var results = await Task.WhenAll(fetchTasks);

        foreach (var result in results)
        {
            if (result is { } image)
            {
                html = html.Replace($"src=\"{image.Src}\"", $"src=\"{image.DataUri}\"");
            }
        }

        return html;
    }

    private async Task<(string Src, string DataUri)?>
    FetchInlineImage(
        AtlassianSettings settings,
        string src,
        Uri baseUri,
        long maxImageBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!Uri.TryCreate(baseUri, src, out var absoluteUri))
            {
                return null;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, absoluteUri);

            request.Headers.Authorization = BuildAuthHeader(settings);

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);

            if (bytes.LongLength == 0 || bytes.LongLength > maxImageBytes)
            {
                return null;
            }

            var contentType =
                response.Content.Headers.ContentType?.MediaType
                ?? GuessImageMediaType(absoluteUri.AbsolutePath)
                ?? "application/octet-stream";

            var dataUri = $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";

            return (src, dataUri);
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to inline image '{src}'.", ex);

            return null;
        }
    }

    private static string?
    GuessImageMediaType(
        string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            _ => null
        };

    public async Task<List<JiraSearchResult>>
    SearchJira(
        AtlassianSettings settings,
        string query,
        JiraFieldFilter project,
        JiraFieldFilter reporter,
        JiraFieldFilter assignee,
        JiraFieldFilter priority,
        JiraFieldFilter status,
        CancellationToken cancellationToken = default,
        IReadOnlyList<string>? knownProjectKeysForNumericLookup = null)
    {
        // A saved filter may carry no search text at all -- built as a
        // list of conditions instead of an always-present "text ~"
        // prefix, so a text-less filter still produces valid JQL instead
        // of an empty/invalid "text ~ *" clause. The caller only invokes
        // this once at least one of query/project/reporter/assignee/
        // priority/status is actually set.
        var conditions = new List<string>();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var trimmedQuery = query.Trim();

            if (JiraIssueKeyPattern.IsMatch(trimmedQuery))
            {
                // "text ~" only searches summary/description/comments, never
                // the issue key itself -- a query that's shaped exactly like
                // one ("CUST-193325") almost certainly means "find this
                // specific ticket", so look it up directly instead of a
                // fuzzy text match that would otherwise come back empty.
                conditions.Add($"key = \"{EscapeForQuery(trimmedQuery.ToUpperInvariant())}\"");
            }
            else if (NumericQueryPattern.IsMatch(trimmedQuery)
                && !string.IsNullOrWhiteSpace(project.Value) && project.Operator == "=")
            {
                // People usually type/paste just the number ("191216"), not
                // the full key -- with exactly one project already picked,
                // that's enough to resolve the full key directly.
                conditions.Add($"key = \"{EscapeForQuery(project.Value.ToUpperInvariant())}-{trimmedQuery}\"");
            }
            else if (NumericQueryPattern.IsMatch(trimmedQuery)
                && knownProjectKeysForNumericLookup is { Count: > 0 })
            {
                // No single project to combine it with -- try the number
                // against every project this site has instead of falling
                // back to "text ~", which doesn't search the key at all and
                // for a bare number tends to surface unrelated issues whose
                // summary happens to contain that number somewhere.
                var candidates =
                    knownProjectKeysForNumericLookup
                        .Take(100)
                        .Select(key => $"\"{EscapeForQuery(key.ToUpperInvariant())}-{trimmedQuery}\"");

                conditions.Add($"key in ({string.Join(", ", candidates)})");
            }
            else
            {
                // Without the trailing "*", JQL's fuzzy "~" match won't
                // catch a short fragment against a longer word once they're
                // more than ~2 edits apart.
                conditions.Add($"text ~ \"{EscapeForQuery(trimmedQuery)}*\"");
            }
        }

        AddJqlCondition(conditions, "project", project, allowComparison: false);
        AddJqlCondition(conditions, "reporter", reporter, allowComparison: false);
        AddJqlCondition(conditions, "assignee", assignee, allowComparison: false);
        AddJqlCondition(conditions, "priority", priority, allowComparison: true);
        AddJqlCondition(conditions, "status", status, allowComparison: false);

        var jql = string.Join(" and ", conditions) + " order by updated desc";

        var baseUrl = settings.BaseUrl.TrimEnd('/');

        // /rest/api/3/search was removed by Atlassian (HTTP 410) in favor of
        // this endpoint -- same query params, just a different path.
        var url =
            $"{baseUrl}/rest/api/3/search/jql"
            + $"?jql={Uri.EscapeDataString(jql)}"
            + "&maxResults=25"
            + "&fields=summary,reporter,assignee,priority,status,project,updated";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Jira search failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        if (!doc.RootElement.TryGetProperty("issues", out var issuesEl)
            || issuesEl.ValueKind != JsonValueKind.Array)
        {
            return new List<JiraSearchResult>();
        }

        return ParseJiraIssues(issuesEl, baseUrl);
    }

    // The Stats section's underlying data source -- unlike SearchJira
    // (a 25-row preview), this pages up to SafetyCap so the result is a
    // usable list for both direct viewing and the "group by" chart, which
    // needs the actual matching issues, not just a count, to aggregate by
    // person/status/priority/project. Module maps to this instance's
    // "Component (migrated)" field, Escalade to its "Escalade" custom
    // field, Request type to its "Request Type" (JSM) field -- all three
    // referenced by display name directly in the JQL, which Jira resolves
    // server-side, so no field id lookup is needed.
    public async Task<List<JiraSearchResult>>
    SearchJiraStats(
        AtlassianSettings settings,
        JiraFieldFilter project,
        JiraFieldFilter assignee,
        JiraFieldFilter status,
        JiraFieldFilter module,
        JiraFieldFilter escalation,
        JiraFieldFilter requestType,
        DateTime? from,
        DateTime? to,
        CancellationToken cancellationToken = default)
    {
        var conditions = new List<string>();

        AddJqlCondition(conditions, "project", project, allowComparison: false);
        AddJqlCondition(conditions, "assignee", assignee, allowComparison: false);
        AddJqlCondition(conditions, "status", status, allowComparison: false);
        AddJqlCondition(conditions, "\"Component (migrated)\"", module, allowComparison: false);
        AddJqlCondition(conditions, "\"Escalade\"", escalation, allowComparison: false);
        AddJqlCondition(conditions, "\"Request Type\"", requestType, allowComparison: false);

        if (from.HasValue)
        {
            conditions.Add($"resolutiondate >= \"{from.Value:yyyy-MM-dd}\"");
        }

        if (to.HasValue)
        {
            // JQL date literals are day-granular -- comparing "< the next
            // day" instead of "<= to" is what makes the To date's own day
            // actually included.
            conditions.Add($"resolutiondate < \"{to.Value.AddDays(1):yyyy-MM-dd}\"");
        }

        if (conditions.Count == 0)
        {
            return new List<JiraSearchResult>();
        }

        var jql = string.Join(" and ", conditions) + " order by updated desc";

        return await PageJiraSearch(
            settings,
            jql,
            "summary,reporter,assignee,priority,status,project,updated,resolutiondate,created",
            safetyCap: 500,
            cancellationToken);
    }

    // The Incident Library's "Import from Jira" bulk-create feature --
    // deliberately requires at least one real condition (project, status,
    // issue type, "resolved only", excluded reporter(s), or the free-form
    // JQL box) so it can never silently become "every issue on the
    // site", same reasoning as SearchJiraStats' own refusal to run
    // unscoped.
    public async Task<List<JiraSearchResult>>
    SearchJiraForIncidentImport(
        AtlassianSettings settings,
        JiraFieldFilter project,
        JiraFieldFilter status,
        JiraFieldFilter issueType,
        bool resolvedOnly,
        IReadOnlyList<string>? excludeReporters,
        string? extraJql,
        CancellationToken cancellationToken = default)
    {
        var conditions = new List<string>();

        AddJqlCondition(conditions, "project", project, allowComparison: false);
        AddJqlCondition(conditions, "status", status, allowComparison: false);
        AddJqlCondition(conditions, "issuetype", issueType, allowComparison: false);

        // Each checked name quoted and comma-joined directly, rather than
        // routed through AddJqlCondition's generic "in"/"not in" comma-
        // split -- the names come from the Import window's own reporter
        // checklist (ImportFromJiraWindow), not typed free text, so
        // there's no reason to risk a display name that happens to
        // contain a comma being split in two.
        if (excludeReporters is { Count: > 0 })
        {
            var quoted = string.Join(", ", excludeReporters.Select(r => $"\"{EscapeForQuery(r)}\""));

            conditions.Add($"reporter not in ({quoted})");
        }

        if (resolvedOnly)
        {
            // The built-in status category, not a specific status name --
            // every custom workflow still maps its own statuses onto "new" /
            // "indeterminate" / "done" (see GetJiraStatusCategories), so
            // this works regardless of how a project names its "resolved"
            // state.
            conditions.Add("statusCategory = Done");
        }

        if (!string.IsNullOrWhiteSpace(extraJql))
        {
            conditions.Add($"({extraJql.Trim()})");
        }

        if (conditions.Count == 0)
        {
            return new List<JiraSearchResult>();
        }

        var jql = string.Join(" and ", conditions) + " order by updated desc";

        return await PageJiraSearch(
            settings,
            jql,
            "summary,reporter,assignee,priority,status,project,updated,resolutiondate,created",
            safetyCap: 200,
            cancellationToken);
    }

    // Shared paging loop behind both SearchJiraStats and
    // SearchJiraForIncidentImport -- /rest/api/3/search/jql pages via an
    // opaque nextPageToken rather than startAt/maxResults offsets.
    private async Task<List<JiraSearchResult>>
    PageJiraSearch(
        AtlassianSettings settings,
        string jql,
        string fields,
        int safetyCap,
        CancellationToken cancellationToken)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var results = new List<JiraSearchResult>();
        string? nextPageToken = null;

        while (results.Count < safetyCap)
        {
            var url =
                $"{baseUrl}/rest/api/3/search/jql?jql={Uri.EscapeDataString(jql)}"
                + $"&maxResults=100&fields={fields}"
                + (nextPageToken != null ? $"&nextPageToken={Uri.EscapeDataString(nextPageToken)}" : "");

            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Jira search failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
            }

            using var doc = JsonDocument.Parse(body);

            if (!doc.RootElement.TryGetProperty("issues", out var issuesEl) || issuesEl.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            var page = ParseJiraIssues(issuesEl, baseUrl);

            results.AddRange(page);

            var isLast = doc.RootElement.TryGetProperty("isLast", out var lastEl) && lastEl.ValueKind == JsonValueKind.True;

            if (isLast || page.Count == 0)
            {
                break;
            }

            nextPageToken = TryGetString(doc.RootElement, "nextPageToken");

            if (string.IsNullOrWhiteSpace(nextPageToken))
            {
                break;
            }
        }

        return results;
    }

    // Fetches just the description, rendered then stripped down to plain
    // text -- used to pre-fill a new IncidentEntry's Description when
    // bulk-importing from Jira. Deliberately lighter than
    // GetJiraIssueDetail (no image inlining: that's meant for one issue
    // viewed on screen, not dozens fetched back to back during an import),
    // and best-effort like the rest of this file's lookups -- one ticket
    // with an unreadable description shouldn't abort the whole import.
    public async Task<string>
    GetJiraIssuePlainDescription(
        AtlassianSettings settings,
        string key,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = settings.BaseUrl.TrimEnd('/');

            var url =
                $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}"
                + "?fields=description&expand=renderedFields";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return "";
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(body);

            var html = TryGetString(doc.RootElement, "renderedFields", "description") ?? "";

            return System.Net.WebUtility.HtmlDecode(StripMarkup(html)).Trim();
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load description for issue '{key}'.", ex);

            return "";
        }
    }

    // Powers Module/Escalade's dropdowns -- rather than free text, these
    // list the field's actual usable values. Goes through the same JQL
    // autocomplete endpoint Jira's own search bar uses (fieldName ->
    // suggested values), rather than the field-context/option admin API:
    // that one 404s/403s for any account without Jira administrator
    // rights, which most API tokens won't have, while this is available
    // to anyone who can search issues at all. Best-effort: falls back to
    // an empty list (leaving the dropdown showing just "(Any)") if the
    // field name doesn't resolve to anything.
    public async Task<List<NameValue>>
    GetJiraFieldOptions(
        AtlassianSettings settings,
        string fieldName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = settings.BaseUrl.TrimEnd('/');

            var url = $"{baseUrl}/rest/api/3/jql/autocompletedata/suggestions?fieldName={Uri.EscapeDataString(fieldName)}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new List<NameValue>();
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(body);

            if (!doc.RootElement.TryGetProperty("results", out var resultsEl) || resultsEl.ValueKind != JsonValueKind.Array)
            {
                return new List<NameValue>();
            }

            return resultsEl.EnumerateArray()
                .Select(el => TryGetString(el, "value"))
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
                .Select(v => new NameValue(v!, v!))
                .ToList();
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load options for field '{fieldName}'.", ex);

            return new List<NameValue>();
        }
    }

    private static readonly string[] EqualityOperators = { "=", "!=", "in", "not in" };
    private static readonly string[] ComparisonOperators = { "=", "!=", ">", ">=", "<", "<=", "in", "not in" };

    // "in"/"not in" take a comma-separated list of values in JQL's own
    // parenthesized syntax; every other operator is a plain "field op
    // value". The operator is restricted to a known-safe set rather than
    // trusted as-is, since it ends up directly in the JQL string, unquoted.
    private static void
    AddJqlCondition(
        List<string> conditions,
        string field,
        JiraFieldFilter filter,
        bool allowComparison)
    {
        if (string.IsNullOrWhiteSpace(filter.Value))
        {
            return;
        }

        var allowedOperators = allowComparison ? ComparisonOperators : EqualityOperators;
        var op = allowedOperators.Contains(filter.Operator) ? filter.Operator : "=";

        if (op is "in" or "not in")
        {
            var values =
                filter.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (values.Length == 0)
            {
                return;
            }

            var quoted = string.Join(", ", values.Select(v => $"\"{EscapeForQuery(v)}\""));

            conditions.Add($"{field} {op} ({quoted})");

            return;
        }

        conditions.Add($"{field} {op} \"{EscapeForQuery(filter.Value)}\"");
    }

    // Shared between plain JQL search and queue browsing below -- both
    // return the same "issues"-shaped array (just under different
    // property names at the top level), each item as {key, fields:{...}}.
    private static List<JiraSearchResult>
    ParseJiraIssues(
        JsonElement issuesEl,
        string baseUrl)
    {
        var results = new List<JiraSearchResult>();

        foreach (var issue in issuesEl.EnumerateArray())
        {
            var key = TryGetString(issue, "key") ?? "";

            results.Add(
                new JiraSearchResult
                {
                    Key = key,
                    Summary = TryGetString(issue, "fields", "summary") ?? "",
                    Project = TryGetString(issue, "fields", "project", "key") ?? "",
                    Reporter = TryGetString(issue, "fields", "reporter", "displayName") ?? "",
                    Assignee = TryGetString(issue, "fields", "assignee", "displayName") ?? "Unassigned",
                    // Not every issue/request type carries a priority --
                    // defaulted the same way Assignee is, rather than left
                    // blank, so the badge always renders something.
                    Priority = TryGetString(issue, "fields", "priority", "name") ?? "No priority",
                    Status = TryGetString(issue, "fields", "status", "name") ?? "",
                    UpdatedDisplay = TryGetString(issue, "fields", "updated") ?? "",
                    ResolvedDateRaw = TryGetString(issue, "fields", "resolutiondate") ?? "",
                    CreatedDateRaw = TryGetString(issue, "fields", "created") ?? "",
                    Url = string.IsNullOrWhiteSpace(key) ? "" : $"{baseUrl}/browse/{key}"
                });
        }

        return results;
    }

    // Jira Service Management-specific: a "queue" is a saved, admin-defined
    // view scoped to one service desk project (e.g. "L1 Incidents") --
    // separate API surface (/rest/servicedeskapi) from plain Jira search,
    // since queues aren't expressed as JQL the REST API exposes.
    public async Task<Dictionary<string, string>>
    GetJiraServiceDesksByProjectKey(
        AtlassianSettings settings,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var byProjectKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var start = 0;

            while (true)
            {
                var url = $"{baseUrl}/rest/servicedeskapi/servicedesk?start={start}&limit=50";

                using var request = new HttpRequestMessage(HttpMethod.Get, url);

                request.Headers.Authorization = BuildAuthHeader(settings);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                using var response = await Client.SendAsync(request, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
                }

                using var doc = JsonDocument.Parse(body);

                if (!doc.RootElement.TryGetProperty("values", out var valuesEl)
                    || valuesEl.ValueKind != JsonValueKind.Array)
                {
                    break;
                }

                var count = 0;

                foreach (var el in valuesEl.EnumerateArray())
                {
                    count++;

                    var id = TryGetString(el, "id");
                    var projectKey = TryGetString(el, "projectKey");

                    if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(projectKey))
                    {
                        byProjectKey[projectKey!] = id!;
                    }
                }

                var isLast =
                    doc.RootElement.TryGetProperty("isLastPage", out var lastEl)
                    && lastEl.ValueKind == JsonValueKind.True;

                if (isLast || count == 0)
                {
                    break;
                }

                start += 50;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: failed to load service desks.", ex);
        }

        return byProjectKey;
    }

    public async Task<List<NameValue>>
    GetJiraQueues(
        AtlassianSettings settings,
        string serviceDeskId,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var results = new List<NameValue>();

        try
        {
            var start = 0;

            while (true)
            {
                var url =
                    $"{baseUrl}/rest/servicedeskapi/servicedesk/{Uri.EscapeDataString(serviceDeskId)}/queue"
                    + $"?start={start}&limit=50";

                using var request = new HttpRequestMessage(HttpMethod.Get, url);

                request.Headers.Authorization = BuildAuthHeader(settings);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                using var response = await Client.SendAsync(request, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
                }

                using var doc = JsonDocument.Parse(body);

                if (!doc.RootElement.TryGetProperty("values", out var valuesEl)
                    || valuesEl.ValueKind != JsonValueKind.Array)
                {
                    break;
                }

                var count = 0;

                foreach (var el in valuesEl.EnumerateArray())
                {
                    count++;

                    var id = TryGetString(el, "id");
                    var name = TryGetString(el, "name");

                    if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                    {
                        results.Add(new NameValue(id!, name!));
                    }
                }

                var isLast =
                    doc.RootElement.TryGetProperty("isLastPage", out var lastEl)
                    && lastEl.ValueKind == JsonValueKind.True;

                if (isLast || count == 0)
                {
                    break;
                }

                start += 50;
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"AtlassianService: failed to load queues for service desk {serviceDeskId}.", ex);
        }

        return results
            .OrderBy(q => q.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<List<JiraSearchResult>>
    GetQueueIssues(
        AtlassianSettings settings,
        string serviceDeskId,
        string queueId,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url =
            $"{baseUrl}/rest/servicedeskapi/servicedesk/{Uri.EscapeDataString(serviceDeskId)}"
            + $"/queue/{Uri.EscapeDataString(queueId)}/issue"
            + "?limit=50&fields=summary,reporter,assignee,priority,status,project,updated";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Failed to load queue: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        if (!doc.RootElement.TryGetProperty("values", out var valuesEl)
            || valuesEl.ValueKind != JsonValueKind.Array)
        {
            return new List<JiraSearchResult>();
        }

        return ParseJiraIssues(valuesEl, baseUrl);
    }

    public async Task<JiraIssueDetail>
    GetJiraIssueDetail(
        AtlassianSettings settings,
        string key,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url =
            $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}"
            + "?fields=summary,description,priority,status,reporter,assignee,project"
            + "&expand=renderedFields";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Failed to load issue: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        var root = doc.RootElement;
        var actualKey = TryGetString(root, "key") ?? key;
        var descriptionHtml = TryGetString(root, "renderedFields", "description") ?? "";

        return new JiraIssueDetail
        {
            Key = actualKey,
            Summary = TryGetString(root, "fields", "summary") ?? "",
            DescriptionHtml = await InlineImages(settings, descriptionHtml, new Uri($"{baseUrl}/"), cancellationToken),
            Priority = TryGetString(root, "fields", "priority", "name") ?? "",
            Status = TryGetString(root, "fields", "status", "name") ?? "",
            Reporter = TryGetString(root, "fields", "reporter", "displayName") ?? "",
            Assignee = TryGetString(root, "fields", "assignee", "displayName") ?? "Unassigned",
            AssigneeAccountId = TryGetString(root, "fields", "assignee", "accountId") ?? "",
            ProjectKey = TryGetString(root, "fields", "project", "key") ?? "",
            Url = $"{baseUrl}/browse/{actualKey}"
        };
    }

    // Jira only allows moving an issue along its workflow's defined
    // transitions -- there's no "set status to X" field update, so the
    // dropdown in the viewer is populated from whatever's actually legal
    // from the issue's current status rather than the full status list.
    // expand=transitions.fields also surfaces each transition's screen
    // fields, which is how a workflow requiring a comment on a specific
    // transition (e.g. "Resolved" needing a resolution note) shows up --
    // there's no other way to know that ahead of a failed attempt.
    public async Task<List<JiraTransition>>
    GetJiraTransitions(
        AtlassianSettings settings,
        string key,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url = $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/transitions?expand=transitions.fields";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Failed to load available statuses: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        var results = new List<JiraTransition>();

        if (!doc.RootElement.TryGetProperty("transitions", out var transitionsEl)
            || transitionsEl.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var transition in transitionsEl.EnumerateArray())
        {
            var id = TryGetString(transition, "id");
            var name = TryGetString(transition, "name") ?? TryGetString(transition, "to", "name");

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var hasFields = transition.TryGetProperty("fields", out var fieldsEl);

            var requiresComment =
                hasFields
                && fieldsEl.TryGetProperty("comment", out var commentFieldEl)
                && commentFieldEl.TryGetProperty("required", out var commentRequiredEl)
                && commentRequiredEl.ValueKind == JsonValueKind.True;

            var requiredFields = new List<JiraRequiredField>();

            if (hasFields)
            {
                foreach (var fieldProp in fieldsEl.EnumerateObject())
                {
                    // Comment goes through "update.comment" below, not a
                    // plain field write, so it's excluded here even
                    // though it shows up in this same schema.
                    if (string.Equals(fieldProp.Name, "comment", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var field = ParseRequiredField(fieldProp);

                    if (field != null)
                    {
                        requiredFields.Add(field);
                    }
                }
            }

            results.Add(
                new JiraTransition
                {
                    Id = id!,
                    Name = name!,
                    RequiresComment = requiresComment,
                    RequiredFields = requiredFields
                });
        }

        // Not every required field is on the transition's own screen --
        // some are enforced by a workflow validator instead (e.g. a
        // "field is required" validator with no screen attached), which
        // this endpoint has no way to expose: it only reports back a
        // generic message like "Le champ Catégories est requis" once the
        // transition is actually attempted, with no field id at all.
        // Field-configuration-level required custom fields, though, show
        // up consistently in editmeta (independent of any screen), so
        // that's used as a best-effort second source and merged in below.
        var editMetaRequiredFields = await GetJiraEditMetaRequiredCustomFields(settings, key, cancellationToken);

        if (editMetaRequiredFields.Count > 0)
        {
            foreach (var transition in results)
            {
                var missing =
                    editMetaRequiredFields
                        .Where(f => !transition.RequiredFields.Any(existing => existing.FieldId == f.FieldId))
                        .ToList();

                if (missing.Count > 0)
                {
                    transition.RequiredFields = transition.RequiredFields.Concat(missing).ToList();
                }
            }
        }

        return results;
    }

    // Field-configuration-level required fields (as opposed to fields
    // required on a specific transition's screen) -- these are what
    // workflow "field is required" validators without their own screen
    // actually check, and editmeta is the only endpoint that reports them.
    // Scoped to customfield_* only: standard fields (summary, priority,
    // etc.) are excluded since they're effectively always already set on
    // an existing issue, and re-forcing them here would block Apply on a
    // value that isn't actually missing.
    private async Task<List<JiraRequiredField>>
    GetJiraEditMetaRequiredCustomFields(
        AtlassianSettings settings,
        string key,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = settings.BaseUrl.TrimEnd('/');

            var url = $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/editmeta";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new List<JiraRequiredField>();
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(body);

            if (!doc.RootElement.TryGetProperty("fields", out var fieldsEl) || fieldsEl.ValueKind != JsonValueKind.Object)
            {
                return new List<JiraRequiredField>();
            }

            var results = new List<JiraRequiredField>();

            foreach (var fieldProp in fieldsEl.EnumerateObject())
            {
                if (!fieldProp.Name.StartsWith("customfield_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var field = ParseRequiredField(fieldProp);

                if (field != null)
                {
                    results.Add(field);
                }
            }

            return results;
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: failed to load editmeta required fields.", ex);

            return new List<JiraRequiredField>();
        }
    }

    // Shared by GetJiraTransitions (transition-screen fields) and
    // GetJiraEditMetaRequiredCustomFields (field-configuration-level
    // fields) -- both report fields in the same {required, name, schema,
    // allowedValues} shape.
    private static JiraRequiredField?
    ParseRequiredField(
        JsonProperty fieldProp)
    {
        var isRequired =
            fieldProp.Value.TryGetProperty("required", out var requiredEl)
            && requiredEl.ValueKind == JsonValueKind.True;

        return isRequired ? BuildFieldMeta(fieldProp) : null;
    }

    // Same shape as ParseRequiredField but without the required check --
    // used when a field's requiredness is already known some other way
    // (e.g. a transition just failed complaining about it by name) and
    // only its id/options are still needed.
    private static JiraRequiredField
    BuildFieldMeta(
        JsonProperty fieldProp)
    {
        var fieldName = TryGetString(fieldProp.Value, "name") ?? fieldProp.Name;

        var isMultiple =
            fieldProp.Value.TryGetProperty("schema", out var schemaEl)
            && string.Equals(TryGetString(schemaEl, "type"), "array", StringComparison.OrdinalIgnoreCase);

        var allowedValues = new List<NameValue>();

        if (fieldProp.Value.TryGetProperty("allowedValues", out var allowedValuesEl)
            && allowedValuesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var option in allowedValuesEl.EnumerateArray())
            {
                var optionId = TryGetString(option, "id");

                // Resolution-like fields use "name"; plain custom
                // select-list options use "value" instead -- checked in
                // that order.
                var optionName = TryGetString(option, "name") ?? TryGetString(option, "value");

                if (!string.IsNullOrWhiteSpace(optionId) && !string.IsNullOrWhiteSpace(optionName))
                {
                    allowedValues.Add(new NameValue(optionId!, optionName!));
                }
            }
        }

        return new JiraRequiredField
        {
            FieldId = fieldProp.Name,
            Name = fieldName,
            AllowsMultiple = isMultiple,
            AllowedValues = allowedValues
        };
    }

    // Reactive fallback for required fields that neither the transition's
    // own screen nor editmeta's "required" flags reveal ahead of time --
    // some workflow validators enforce a field without marking it required
    // anywhere queryable, and only complain (by field name, no id) once a
    // transition is actually attempted. Looks the name(s) up against
    // editmeta -- which lists every editable field, required or not -- to
    // recover the field id/options so the UI can ask for it and retry.
    public async Task<List<JiraRequiredField>>
    GetJiraFieldsByName(
        AtlassianSettings settings,
        string key,
        List<string> fieldNames,
        CancellationToken cancellationToken = default)
    {
        if (fieldNames.Count == 0)
        {
            return new List<JiraRequiredField>();
        }

        try
        {
            var baseUrl = settings.BaseUrl.TrimEnd('/');

            var url = $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/editmeta";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = BuildAuthHeader(settings);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await Client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new List<JiraRequiredField>();
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(body);

            if (!doc.RootElement.TryGetProperty("fields", out var fieldsEl) || fieldsEl.ValueKind != JsonValueKind.Object)
            {
                return new List<JiraRequiredField>();
            }

            var results = new List<JiraRequiredField>();

            foreach (var fieldProp in fieldsEl.EnumerateObject())
            {
                var name = (TryGetString(fieldProp.Value, "name") ?? fieldProp.Name).Trim();

                if (!fieldNames.Any(n => string.Equals(n.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                results.Add(BuildFieldMeta(fieldProp));
            }

            return results;
        }
        catch (Exception ex)
        {
            Logger.Error("AtlassianService: failed to look up fields by name.", ex);

            return new List<JiraRequiredField>();
        }
    }

    // Matches the field name out of Jira's plain-text validator messages
    // ("Le champ Catégorie composant est requis", or the English
    // equivalents) -- there's no structured field id in these, only a
    // human-readable sentence naming the field.
    private static readonly Regex[] MissingFieldMessagePatterns =
    {
        new(@"champ\s+(.+?)\s+est\s+requis", RegexOptions.IgnoreCase),
        new(@"field\s+'(.+?)'\s+is\s+required", RegexOptions.IgnoreCase),
        new(@"'(.+?)'\s+field\s+is\s+required", RegexOptions.IgnoreCase),
    };

    public static List<string>
    TryExtractMissingFieldNames(
        string errorText)
    {
        var names = new List<string>();

        var jsonStart = errorText.IndexOf('{');

        if (jsonStart < 0)
        {
            return names;
        }

        try
        {
            using var doc = JsonDocument.Parse(errorText[jsonStart..]);

            if (!doc.RootElement.TryGetProperty("errorMessages", out var messagesEl)
                || messagesEl.ValueKind != JsonValueKind.Array)
            {
                return names;
            }

            foreach (var messageEl in messagesEl.EnumerateArray())
            {
                var message = messageEl.GetString();

                if (string.IsNullOrWhiteSpace(message))
                {
                    continue;
                }

                foreach (var pattern in MissingFieldMessagePatterns)
                {
                    var match = pattern.Match(message);

                    if (match.Success)
                    {
                        names.Add(match.Groups[1].Value.Trim());

                        break;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Not a JSON body (or not the shape expected) -- nothing to
            // extract, fall through to the empty list.
        }

        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task
    TransitionJiraIssue(
        AtlassianSettings settings,
        string key,
        string transitionId,
        string? commentText,
        List<JiraRequiredField> requiredFieldValues,
        List<NameValue> mentionCandidates,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url = $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/transitions";

        var payload = new Dictionary<string, object> { ["transition"] = new { id = transitionId } };

        if (!string.IsNullOrWhiteSpace(commentText))
        {
            payload["update"] =
                new
                {
                    comment = new object[]
                    {
                        new { add = new { body = BuildAdfDocument(commentText, mentionCandidates) } }
                    }
                };
        }

        var fieldsWithValues =
            requiredFieldValues.Where(f => !string.IsNullOrWhiteSpace(f.EnteredValue)).ToList();

        if (fieldsWithValues.Count > 0)
        {
            var fieldsPayload = new Dictionary<string, object>();

            foreach (var field in fieldsWithValues)
            {
                if (!field.HasAllowedValues)
                {
                    // A required field with no allowedValues is most
                    // likely a plain text/textarea custom field -- sent
                    // as-is. If it's actually some other field type,
                    // Jira's own 400 response (surfaced below) says so.
                    fieldsPayload[field.FieldId] = field.EnteredValue;

                    continue;
                }

                fieldsPayload[field.FieldId] =
                    field.AllowsMultiple
                        ? new object[] { new { id = field.EnteredValue } }
                        : new { id = field.EnteredValue };
            }

            payload["fields"] = fieldsPayload;
        }

        var json = JsonSerializer.Serialize(payload);

        using var request =
            new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        request.Headers.Authorization = BuildAuthHeader(settings);

        using var response = await Client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            throw new Exception($"Failed to change status: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }
    }

    // Scoped to who can actually be assigned this specific issue (project
    // role/permission-aware), unlike GetJiraUsers' org-wide best-effort
    // list used for the search filter.
    public async Task<List<NameValue>>
    GetJiraAssignableUsers(
        AtlassianSettings settings,
        string key,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url =
            $"{baseUrl}/rest/api/3/user/assignable/search"
            + $"?issueKey={Uri.EscapeDataString(key)}&maxResults=100";

        var users = await GetJsonArray(settings, url, cancellationToken);

        return users
            .Select(el => new NameValue(TryGetString(el, "accountId") ?? "", TryGetString(el, "displayName") ?? ""))
            .Where(nv => !string.IsNullOrWhiteSpace(nv.Value) && !string.IsNullOrWhiteSpace(nv.Display))
            .OrderBy(nv => nv.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task
    SetJiraAssignee(
        AtlassianSettings settings,
        string key,
        string? accountId,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url = $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/assignee";

        var payload = JsonSerializer.Serialize(new { accountId });

        using var request =
            new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };

        request.Headers.Authorization = BuildAuthHeader(settings);

        using var response = await Client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            throw new Exception($"Failed to change assignee: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }
    }

    public async Task<List<JiraComment>>
    GetJiraComments(
        AtlassianSettings settings,
        string key,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        var url =
            $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/comment"
            + "?expand=renderedBody&orderBy=-created&maxResults=100";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Authorization = BuildAuthHeader(settings);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await Client.SendAsync(request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Failed to load comments: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }

        using var doc = JsonDocument.Parse(body);

        var results = new List<JiraComment>();

        if (!doc.RootElement.TryGetProperty("comments", out var commentsEl)
            || commentsEl.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var comment in commentsEl.EnumerateArray())
        {
            // "jsdPublic" only exists at all on a Service Management
            // issue's comments -- its absence just means there's no
            // internal/public distinction to show for this one.
            var hasVisibilityInfo = comment.TryGetProperty("jsdPublic", out var jsdPublicEl);

            var renderedBody = TryGetString(comment, "renderedBody") ?? "";

            results.Add(
                new JiraComment
                {
                    Author = TryGetString(comment, "author", "displayName") ?? "",
                    Created = TryGetString(comment, "created") ?? "",
                    Body = System.Net.WebUtility.HtmlDecode(StripMarkup(renderedBody)),
                    IsPublic = !hasVisibilityInfo || jsdPublicEl.ValueKind == JsonValueKind.True,
                    HasVisibilityInfo = hasVisibilityInfo
                });
        }

        return results;
    }

    // Service Management issues get the internal/public distinction
    // correctly via the request-comment API (plain-text body, "public"
    // flag); a plain Jira issue has no such concept, so it just goes
    // through the regular issue-comment API instead (which, unlike the
    // service desk one, requires the body wrapped in Atlassian Document
    // Format rather than plain text). mentionCandidates is the pool
    // "@Display Name" is matched against and turned into a real mention
    // (JSD's own "[~accountid:X]" syntax, or an ADF mention node) --
    // there's no live-search/typeahead here, it's whoever's already
    // fetched as assignable on this issue.
    public async Task
    PostJiraComment(
        AtlassianSettings settings,
        string key,
        string bodyText,
        bool isPublic,
        bool useServiceDeskApi,
        List<NameValue> mentionCandidates,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = settings.BaseUrl.TrimEnd('/');

        string url;
        string payload;

        if (useServiceDeskApi)
        {
            url = $"{baseUrl}/rest/servicedeskapi/request/{Uri.EscapeDataString(key)}/comment";

            payload =
                JsonSerializer.Serialize(
                    new { body = ConvertMentionsToJsdSyntax(bodyText, mentionCandidates), @public = isPublic });
        }
        else
        {
            url = $"{baseUrl}/rest/api/3/issue/{Uri.EscapeDataString(key)}/comment";

            payload = JsonSerializer.Serialize(new { body = BuildAdfDocument(bodyText, mentionCandidates) });
        }

        using var request =
            new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };

        request.Headers.Authorization = BuildAuthHeader(settings);

        using var response = await Client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            throw new Exception($"Failed to add comment: HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n{body}");
        }
    }

    // JSD's request-comment API takes a plain-text body -- its mention
    // syntax is this bracket form, "[~accountid:<id>]", rather than any
    // kind of markup.
    private static string
    ConvertMentionsToJsdSyntax(
        string text,
        List<NameValue> mentionCandidates)
    {
        foreach (var user in mentionCandidates.OrderByDescending(u => u.Display.Length))
        {
            if (string.IsNullOrWhiteSpace(user.Display) || string.IsNullOrWhiteSpace(user.Value))
            {
                continue;
            }

            text = text.Replace($"@{user.Display}", $"[~accountid:{user.Value}]", StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }

    // Builds a single-paragraph Atlassian Document Format doc, splitting
    // out any "@Display Name" match against mentionCandidates into a real
    // ADF mention node instead of leaving it as plain "@Name" text.
    private static object
    BuildAdfDocument(
        string text,
        List<NameValue> mentionCandidates)
    {
        var names =
            mentionCandidates
                .Where(u => !string.IsNullOrWhiteSpace(u.Display) && !string.IsNullOrWhiteSpace(u.Value))
                .OrderByDescending(u => u.Display.Length)
                .Select(u => System.Text.RegularExpressions.Regex.Escape(u.Display))
                .ToList();

        var content = new List<object>();

        if (names.Count == 0)
        {
            content.Add(new { type = "text", text });
        }
        else
        {
            var pattern = "@(" + string.Join("|", names) + ")";
            var lastIndex = 0;

            foreach (System.Text.RegularExpressions.Match match
                in System.Text.RegularExpressions.Regex.Matches(text, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                if (match.Index > lastIndex)
                {
                    content.Add(new { type = "text", text = text[lastIndex..match.Index] });
                }

                var matchedName = match.Groups[1].Value;

                var user =
                    mentionCandidates.First(u => string.Equals(u.Display, matchedName, StringComparison.OrdinalIgnoreCase));

                content.Add(new { type = "mention", attrs = new { id = user.Value, text = $"@{user.Display}" } });

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < text.Length)
            {
                content.Add(new { type = "text", text = text[lastIndex..] });
            }

            if (content.Count == 0)
            {
                content.Add(new { type = "text", text = "" });
            }
        }

        return new
        {
            type = "doc",
            version = 1,
            content = new object[] { new { type = "paragraph", content = content.ToArray() } }
        };
    }

    private static string?
    TryGetString(
        JsonElement element,
        params string[] path)
    {
        var current = element;

        foreach (var segment in path)
        {
            if (current.ValueKind != JsonValueKind.Object
                || !current.TryGetProperty(segment, out var next))
            {
                return null;
            }

            current = next;
        }

        return current.ValueKind == JsonValueKind.String
            ? current.GetString()
            : null;
    }

    // Confluence excerpts come back with @@@hl@@@/@@@endhl@@@ highlight
    // markers (and occasionally raw HTML) around matched terms -- neither
    // renders as plain text, so both are stripped for a clean snippet.
    private static string
    StripMarkup(
        string excerpt) =>
        System.Text.RegularExpressions.Regex
            .Replace(excerpt, "@@@(end)?hl@@@|<[^>]+>", "")
            .Trim();
}
