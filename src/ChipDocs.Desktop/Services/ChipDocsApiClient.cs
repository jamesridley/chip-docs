using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ChipDocs.Contracts;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Imports;
using ChipDocs.Contracts.Notes;

namespace ChipDocs.Desktop.Services;

/// <summary>Typed wrapper around the ChipDocs API. The desktop app never talks to Postgres directly.</summary>
public sealed class ChipDocsApiClient(HttpClient http)
{
    public Uri? BaseAddress => http.BaseAddress;

    public async Task<IReadOnlyList<ChipListItem>> ListChipsAsync(
        string? search, Guid? manufacturerId, bool newestFirst, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search))
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (manufacturerId is { } id)
            query.Add($"manufacturerId={id}");
        if (newestFirst)
            query.Add("sort=recent");

        var url = query.Count == 0 ? "api/chips" : $"api/chips?{string.Join('&', query)}";
        return await GetAsync<List<ChipListItem>>(url, ct);
    }

    public Task<ChipDetails> GetChipAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<ChipDetails>($"api/chips/{id}", ct);

    public async Task<IReadOnlyList<ManufacturerListItem>> ListManufacturersAsync(CancellationToken ct = default) =>
        await GetAsync<List<ManufacturerListItem>>("api/manufacturers", ct);

    /// <summary>Uploads a PDF and returns what the API read from it. Nothing is added to the library yet.</summary>
    public async Task<PdfImportPreview> ImportPdfAsync(Stream pdf, string fileName, CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();
        var file = new StreamContent(pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", fileName);

        using var response = await http.PostAsync("api/imports/pdf", content, ct);
        return await ReadAsync<PdfImportPreview>(response, ct);
    }

    public async Task<ChipDetails> CreateChipAsync(CreateChipRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/chips", request, ct);
        return await ReadAsync<ChipDetails>(response, ct);
    }

    // ---- Notes and templates ----

    public async Task<IReadOnlyList<NoteTemplateListItem>> ListNoteTemplatesAsync(CancellationToken ct = default) =>
        await GetAsync<List<NoteTemplateListItem>>("api/note-templates", ct);

    public Task<NoteTemplateDetails> GetNoteTemplateAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<NoteTemplateDetails>($"api/note-templates/{id}", ct);

    public async Task<NoteTemplateDetails> SaveNoteTemplateAsync(
        Guid? id, SaveNoteTemplateRequest request, CancellationToken ct = default)
    {
        using var response = id is { } existing
            ? await http.PutAsJsonAsync($"api/note-templates/{existing}", request, ct)
            : await http.PostAsJsonAsync("api/note-templates", request, ct);
        return await ReadAsync<NoteTemplateDetails>(response, ct);
    }

    public async Task DeleteNoteTemplateAsync(Guid id, CancellationToken ct = default)
    {
        using var response = await http.DeleteAsync($"api/note-templates/{id}", ct);
        await EnsureSuccessAsync(response, ct);
    }

    public Task<ChipNote> GetChipNoteAsync(Guid chipId, CancellationToken ct = default) =>
        GetAsync<ChipNote>($"api/chips/{chipId}/note", ct);

    /// <summary>Saves one section. On a conflict, returns what the other person saved instead of throwing.</summary>
    public async Task<(bool Saved, ChipNoteSectionItem Section)> SaveNoteSectionAsync(
        Guid chipId, string key, SaveNoteSectionRequest request, CancellationToken ct = default)
    {
        using var response = await http.PutAsJsonAsync(
            $"api/chips/{chipId}/note/sections/{Uri.EscapeDataString(key)}", request, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var theirs = await response.Content.ReadFromJsonAsync<ChipNoteSectionItem>(ct);
            return (false, theirs!);
        }

        return (true, await ReadAsync<ChipNoteSectionItem>(response, ct));
    }

    public async Task<ChipNote> SetNoteTemplateAsync(Guid chipId, Guid? templateId, CancellationToken ct = default)
    {
        using var response = await http.PutAsJsonAsync(
            $"api/chips/{chipId}/note/template", new SetNoteTemplateRequest(templateId), ct);
        return await ReadAsync<ChipNote>(response, ct);
    }

    public async Task<IReadOnlyList<Backlink>> GetBacklinksAsync(Guid chipId, CancellationToken ct = default) =>
        await GetAsync<List<Backlink>>($"api/chips/{chipId}/backlinks", ct);

    public Task<LinkTarget> ResolveLinkAsync(string target, Guid? chipId, CancellationToken ct = default) =>
        GetAsync<LinkTarget>(
            $"api/links/resolve?target={Uri.EscapeDataString(target)}{(chipId is { } id ? $"&chipId={id}" : "")}", ct);

    // ---- AI drafts ----

    public Task<AiStatus> GetAiStatusAsync(CancellationToken ct = default) => GetAsync<AiStatus>("api/ai/status", ct);

    /// <summary>Queues an AI draft of one section; it's written in the background.</summary>
    public async Task<NoteDraftItem> DraftSectionAsync(Guid chipId, string key, CancellationToken ct = default)
    {
        using var response = await http.PostAsync($"api/chips/{chipId}/note/sections/{Uri.EscapeDataString(key)}/draft", null, ct);
        return await ReadAsync<NoteDraftItem>(response, ct);
    }

    /// <summary>Queues AI drafts of every empty section.</summary>
    public async Task<DraftNoteResult> DraftEmptySectionsAsync(Guid chipId, CancellationToken ct = default)
    {
        using var response = await http.PostAsync($"api/chips/{chipId}/note/draft", null, ct);
        return await ReadAsync<DraftNoteResult>(response, ct);
    }

    /// <summary>Accepts a ready draft. On a conflict, returns the section as it is now instead of throwing.</summary>
    public async Task<(bool Saved, ChipNoteSectionItem Section)> AcceptDraftAsync(
        Guid chipId, string key, uint? version, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync(
            $"api/chips/{chipId}/note/sections/{Uri.EscapeDataString(key)}/draft/accept", new AcceptDraftRequest(version), ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return (false, (await response.Content.ReadFromJsonAsync<ChipNoteSectionItem>(ct))!);
        }

        return (true, await ReadAsync<ChipNoteSectionItem>(response, ct));
    }

    public async Task DiscardDraftAsync(Guid chipId, string key, CancellationToken ct = default)
    {
        using var response = await http.DeleteAsync($"api/chips/{chipId}/note/sections/{Uri.EscapeDataString(key)}/draft", ct);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            await EnsureSuccessAsync(response, ct);
        }
    }

    public Task<DocumentPageText> GetPageTextAsync(Guid revisionId, int page, CancellationToken ct = default) =>
        GetAsync<DocumentPageText>($"api/document-revisions/{revisionId}/pages/{page}", ct);

    /// <summary>Downloads a revision's PDF to a temp folder (once per revision) and returns the local path.</summary>
    public async Task<string> DownloadRevisionAsync(Guid revisionId, string fileName, CancellationToken ct = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), "ChipDocs", revisionId.ToString("N"));
        var path = Path.Combine(folder, SafeFileName(fileName));
        if (File.Exists(path))
        {
            return path;
        }

        Directory.CreateDirectory(folder);
        using var response = await http.GetAsync(
            $"api/document-revisions/{revisionId}/file", HttpCompletionOption.ResponseHeadersRead, ct);
        await EnsureSuccessAsync(response, ct);

        var partial = path + ".download";
        await using (var file = File.Create(partial))
        {
            await response.Content.CopyToAsync(file, ct);
        }

        File.Move(partial, path, overwrite: true);
        return path;
    }

    private async Task<T> GetAsync<T>(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        return await ReadAsync<T>(response, ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<T>(ct)
               ?? throw new ApiException("The API returned an empty response.", response.StatusCode);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new ApiException(ApiException.Describe(response.StatusCode, body), response.StatusCode);
        }
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return safe.Length == 0 ? "document.pdf" : safe;
    }
}

/// <summary>The API answered with an error; the message is written for the user.</summary>
public sealed class ApiException(string message, HttpStatusCode statusCode) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>Turns a validation problem, conflict message or problem details body into one sentence.</summary>
    internal static string Describe(HttpStatusCode status, string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.String && root.GetString() is { Length: > 0 } text)
            {
                return text;
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                {
                    return string.Join(" ", errors.EnumerateObject()
                        .SelectMany(p => p.Value.EnumerateArray())
                        .Select(v => v.GetString()));
                }

                if (root.TryGetProperty("detail", out var detail) && detail.GetString() is { Length: > 0 } d)
                {
                    return d;
                }

                if (root.TryGetProperty("title", out var title) && title.GetString() is { Length: > 0 } t)
                {
                    return t;
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON; fall through.
        }

        return $"The API returned {(int)status} {status}.";
    }
}
