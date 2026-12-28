using KubaToolKit.Modules.ApiClient.Models;
using KubaToolKit.Shared.Services;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KubaToolKit.Modules.ApiClient;

public class ApiClientService
{
    private static readonly HttpClient Client =
        new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(100)
        };

    // A response with no declared Content-Length (chunked transfer
    // encoding) still gets buffered whole below -- there's no size to
    // check in advance for that case -- but this at least stops the
    // common case (a server that reports a huge body up front) from
    // being read into memory for nothing.
    private const long MaxResponseBodySize = 10 * 1024 * 1024;

    // The leading "$" is optional so this also matches Postman's dynamic
    // variables ({{$guid}}, {{$randomInt}}, ...), generated fresh by
    // PostmanDynamicVariables instead of looked up in the environment.
    private static readonly Regex VariablePattern =
        new(@"\{\{(\$?\w+)\}\}", RegexOptions.Compiled);

    // A Postman ":name" path segment -- distinct from {{var}} above, and
    // only matched right after a '/' so a literal port number in a URL
    // (host:8080) is never mistaken for one.
    private static readonly Regex PathVariablePattern =
        new(@"(?<=/):(\w+)", RegexOptions.Compiled);

    public async Task<ApiResponseResult>
    SendAsync(
        string method,
        string url,
        List<HeaderItem> headers,
        RequestBody body,
        AuthConfig auth,
        Dictionary<string, string>? variables = null,
        List<HeaderItem>? pathVariables = null,
        CancellationToken cancellationToken = default)
    {
        url = SubstitutePathVariables(url, pathVariables);
        url = SubstituteVariables(url, variables);

        var unresolvedPathVariable = PathVariablePattern.Match(url);

        if (unresolvedPathVariable.Success)
        {
            throw new InvalidOperationException(
                $"The path variable '{unresolvedPathVariable.Value}' has no value set. "
                + "Fill it in under Path Variables and try again.");
        }

        var unresolvedUrlVariable = VariablePattern.Match(url);

        if (unresolvedUrlVariable.Success)
        {
            // Left as a raw {{...}} placeholder, this reaches
            // HttpRequestMessage below as a relative/garbage URI and fails
            // there with a generic "invalid request URI" exception that
            // gives no hint it's actually a missing variable -- usually
            // because no environment (or the wrong one) is selected.
            throw new InvalidOperationException(
                unresolvedUrlVariable.Groups[1].Value.StartsWith("$", StringComparison.Ordinal)
                    ? $"The dynamic variable '{unresolvedUrlVariable.Value}' is not supported."
                    : $"The variable '{unresolvedUrlVariable.Value}' is not defined in the "
                        + "currently selected environment. Check the environment picker "
                        + "(top of the API Client tab) and try again.");
        }

        using var request =
            new HttpRequestMessage(
                new HttpMethod(method),
                url);

        string? explicitContentType = null;

        foreach (var header in headers)
        {
            if (!header.Enabled
                || string.IsNullOrWhiteSpace(header.Key))
            {
                continue;
            }

            var headerValue =
                SubstituteVariables(header.Value, variables)
                ?? "";

            EnsureResolved(headerValue, $"header '{header.Key}'");

            if (string.Equals(
                    header.Key,
                    "Content-Type",
                    StringComparison.OrdinalIgnoreCase))
            {
                explicitContentType = headerValue;
                continue;
            }

            request.Headers.TryAddWithoutValidation(
                header.Key,
                headerValue);
        }

        if (AllowsBody(method))
        {
            request.Content =
                await BuildContentAsync(
                    body,
                    variables,
                    explicitContentType,
                    cancellationToken);
        }

        if (!request.Headers.Contains("User-Agent"))
        {
            request.Headers.TryAddWithoutValidation(
                "User-Agent",
                "KubaToolKit/1.0");
        }

        if (!request.Headers.Contains("Accept"))
        {
            request.Headers.TryAddWithoutValidation(
                "Accept",
                "*/*");
        }

        ApplyAuth(request, auth, variables);

        var stopwatch =
            Stopwatch.StartNew();

        using var response =
            await Client.SendAsync(
                request,
                cancellationToken);

        var contentLength =
            response.Content.Headers.ContentLength;

        var responseBody =
            contentLength.HasValue && contentLength.Value > MaxResponseBodySize
                ? $"[Response body is {contentLength.Value / 1024.0 / 1024.0:0.0} MB, over the "
                  + $"{MaxResponseBodySize / 1024.0 / 1024.0:0} MB limit for displaying here -- not loaded.]"
                : await response.Content.ReadAsStringAsync(
                    cancellationToken);

        stopwatch.Stop();

        return new ApiResponseResult
        {
            StatusCode = (int)response.StatusCode,
            ReasonPhrase = response.ReasonPhrase ?? "",
            ElapsedMs = stopwatch.ElapsedMilliseconds,
            Headers = BuildHeaderText(response),
            Body = responseBody
        };
    }

    internal static bool
    AllowsBody(
        string method) =>
        !string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase);

    private static async Task<HttpContent?>
    BuildContentAsync(
        RequestBody body,
        Dictionary<string, string>? variables,
        string? explicitContentType,
        CancellationToken cancellationToken)
    {
        switch (body.Mode)
        {
            case "formdata":

                var formData = new MultipartFormDataContent();

                foreach (var field in body.FormData)
                {
                    if (!field.Enabled
                        || string.IsNullOrWhiteSpace(field.Key))
                    {
                        continue;
                    }

                    var formFieldValue =
                        SubstituteVariables(field.Value, variables) ?? "";

                    EnsureResolved(formFieldValue, $"body field '{field.Key}'");

                    formData.Add(
                        new StringContent(formFieldValue),
                        field.Key);
                }

                return formData;

            case "urlencoded":

                var pairs = new List<KeyValuePair<string, string>>();

                foreach (var field in body.UrlEncoded)
                {
                    if (!field.Enabled || string.IsNullOrWhiteSpace(field.Key))
                    {
                        continue;
                    }

                    var fieldValue =
                        SubstituteVariables(field.Value, variables) ?? "";

                    EnsureResolved(fieldValue, $"body field '{field.Key}'");

                    pairs.Add(new KeyValuePair<string, string>(field.Key, fieldValue));
                }

                return new FormUrlEncodedContent(pairs);

            case "binary":

                if (string.IsNullOrWhiteSpace(body.BinaryFilePath)
                    || !File.Exists(body.BinaryFilePath))
                {
                    return null;
                }

                var fileContent =
                    new ByteArrayContent(
                        await File.ReadAllBytesAsync(
                            body.BinaryFilePath,
                            cancellationToken));

                fileContent.Headers.ContentType =
                    MediaTypeHeaderValue.Parse(
                        string.IsNullOrWhiteSpace(explicitContentType)
                            ? "application/octet-stream"
                            : explicitContentType);

                return fileContent;

            case "graphql":

                var query = SubstituteVariables(body.GraphQlQuery, variables) ?? "";
                var variablesText = SubstituteVariables(body.GraphQlVariables, variables);

                EnsureResolved(query, "GraphQL query");
                EnsureResolved(variablesText, "GraphQL variables");

                JsonNode? variablesNode = null;

                if (!string.IsNullOrWhiteSpace(variablesText))
                {
                    try
                    {
                        variablesNode = JsonNode.Parse(variablesText);
                    }
                    catch (JsonException)
                    {
                        variablesNode = null;
                    }
                }

                var payload =
                    new JsonObject
                    {
                        ["query"] = query,
                        ["variables"] = variablesNode ?? new JsonObject()
                    };

                return new StringContent(
                    payload.ToJsonString(),
                    Encoding.UTF8,
                    "application/json");

            case "none":

                return null;

            default: // raw

                var raw = SubstituteVariables(body.Raw, variables);

                EnsureResolved(raw, "body");

                if (string.IsNullOrEmpty(raw))
                {
                    return null;
                }

                var rawContent = new StringContent(raw, Encoding.UTF8);

                rawContent.Headers.ContentType =
                    MediaTypeHeaderValue.Parse(
                        !string.IsNullOrWhiteSpace(explicitContentType)
                            ? explicitContentType
                            : !string.IsNullOrWhiteSpace(body.RawContentType)
                                ? body.RawContentType
                                : "application/json");

                return rawContent;
        }
    }

    private static string
    SubstitutePathVariables(
        string url,
        List<HeaderItem>? pathVariables)
    {
        if (pathVariables == null || pathVariables.Count == 0)
        {
            return url;
        }

        return PathVariablePattern.Replace(
            url,
            match =>
            {
                var variable =
                    pathVariables.FirstOrDefault(p =>
                        string.Equals(p.Key, match.Groups[1].Value, StringComparison.Ordinal));

                return variable != null
                    ? Uri.EscapeDataString(variable.Value ?? "")
                    : match.Value;
            });
    }

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(text))]
    private static string?
    SubstituteVariables(
        string? text,
        Dictionary<string, string>? variables)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        return VariablePattern.Replace(
            text,
            match =>
            {
                var name = match.Groups[1].Value;

                if (name.StartsWith("$", StringComparison.Ordinal))
                {
                    return PostmanDynamicVariables.TryGenerate(name, out var dynamicValue)
                        ? dynamicValue
                        : match.Value;
                }

                return variables != null && variables.TryGetValue(name, out var value)
                    ? value
                    : match.Value;
            });
    }

    // Headers and body fields had no equivalent of the URL's unresolved-
    // variable check above -- a missing environment variable there was
    // substituted into nothing, left as the literal "{{name}}" text, and
    // sent to the real API as-is. The server then rejected that garbled
    // value (e.g. a FormatException parsing "{{localisationId}}" as a
    // number) with its own confusing error, giving no hint the actual
    // problem was a variable missing on this side.
    private static void
    EnsureResolved(
        string? text,
        string context)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var match = VariablePattern.Match(text);

        if (!match.Success)
        {
            return;
        }

        throw new InvalidOperationException(
            match.Groups[1].Value.StartsWith("$", StringComparison.Ordinal)
                ? $"The dynamic variable '{match.Value}' in {context} is not supported."
                : $"The variable '{match.Value}' in {context} is not defined in the "
                    + "currently selected environment. Check the environment picker "
                    + "(top of the API Client tab) and try again.");
    }

    private static string
    MaskForLog(
        string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(empty)";
        }

        return value.Length <= 12
            ? value
            : $"{value[..12]}…({value.Length} chars)";
    }

    private static void
    ApplyAuth(
        HttpRequestMessage request,
        AuthConfig auth,
        Dictionary<string, string>? variables)
    {
        switch (auth.Type)
        {
            case AuthType.Bearer:

                var token =
                    SubstituteVariables(auth.BearerToken, variables);

                EnsureResolved(token, "Bearer token");

                Logger.Debug(
                    $"ApiClientService: ApplyAuth Bearer -- raw='{MaskForLog(auth.BearerToken)}', "
                    + $"after substitution='{MaskForLog(token)}', "
                    + $"{variables?.Count ?? 0} environment variable(s) available.");

                if (!string.IsNullOrWhiteSpace(token))
                {
                    request.Headers.Authorization =
                        new AuthenticationHeaderValue(
                            "Bearer",
                            token);
                }

                break;

            case AuthType.Basic:

                var username =
                    SubstituteVariables(auth.Username, variables);

                var password =
                    SubstituteVariables(auth.Password, variables);

                EnsureResolved(username, "Basic auth username");
                EnsureResolved(password, "Basic auth password");

                var credentials =
                    Convert.ToBase64String(
                        Encoding.UTF8.GetBytes(
                            $"{username}:{password}"));

                request.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Basic",
                        credentials);

                break;

            case AuthType.ApiKey:

                if (!string.IsNullOrWhiteSpace(auth.ApiKeyName))
                {
                    var apiKeyValue =
                        SubstituteVariables(auth.ApiKeyValue, variables);

                    EnsureResolved(apiKeyValue, "API key value");

                    request.Headers.TryAddWithoutValidation(
                        auth.ApiKeyName,
                        apiKeyValue);
                }

                break;
        }
    }

    private static string
    BuildHeaderText(
        HttpResponseMessage response)
    {
        var lines = new List<string>();

        foreach (var header in response.Headers)
        {
            lines.Add(
                $"{header.Key}: {string.Join(", ", header.Value)}");
        }

        foreach (var header in response.Content.Headers)
        {
            lines.Add(
                $"{header.Key}: {string.Join(", ", header.Value)}");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
