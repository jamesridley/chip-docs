using System.Net.Http.Json;
using ChipDocs.Contracts.Chips;

namespace ChipDocs.Desktop.Services;

/// <summary>Typed wrapper around the ChipDocs API. The desktop app never talks to Postgres directly.</summary>
public sealed class ChipDocsApiClient(HttpClient http)
{
    public async Task<IReadOnlyList<ChipListItem>> ListChipsAsync(string? search, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(search)
            ? "api/chips"
            : $"api/chips?search={Uri.EscapeDataString(search.Trim())}";

        return await http.GetFromJsonAsync<List<ChipListItem>>(url, ct) ?? [];
    }
}
