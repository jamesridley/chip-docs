using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Imports;
using ChipDocs.Contracts.Notes;
using ChipDocs.Core;
using ChipDocs.Tests.Infrastructure;

namespace ChipDocs.Tests;

/// <summary>AI drafts end to end through the API, with a stand-in for Claude.</summary>
[Collection(ApiCollection.Name)]
public sealed class DraftEndpointsTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Empty_section_draft_is_written_from_the_pdf_and_only_used_once_accepted()
    {
        var (chip, docNumber) = await CreateChipWithDatasheetAsync();

        var queued = await _client.PostAsync($"/api/chips/{chip.Id}/note/sections/power/draft", null);
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);

        var section = await WaitForDraftAsync(chip.Id, "power");
        Assert.Equal(DraftStatuses.Ready, section.Draft!.Status);
        Assert.Equal("", section.BodyMarkdown); // Nothing goes into the note until it's reviewed.
        Assert.Contains($"supply is 3.3 V. [[{docNumber}#p2|p.2]]", section.Draft.Markdown);
        Assert.Contains($"Talks over UART. [[{docNumber}#p1|p.1]]", section.Draft.Markdown);
        Assert.Contains("(whole PDF, 2 pages)", section.Draft.Sources);

        var request = fixture.Generator.Requests.Last(r => r.PartNumber == chip.PartNumber);
        Assert.Equal("Power & supply", request.Heading);
        Assert.NotNull(request.Guidance);
        Assert.Null(request.CurrentText);
        Assert.IsType<PdfContent>(Assert.Single(request.Documents).Content);

        // The citation links resolve to the document's pages.
        var note = (await _client.GetFromJsonAsync<ChipNote>($"/api/chips/{chip.Id}/note"))!;
        Assert.True(note.CanDraft);
        Assert.Equal((LinkKinds.Page, 2), (note.Links[$"{docNumber}#p2"].Kind, note.Links[$"{docNumber}#p2"].Page));

        var accepted = await _client.PostAsJsonAsync(
            $"/api/chips/{chip.Id}/note/sections/power/draft/accept", new AcceptDraftRequest(section.Version));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var saved = (await accepted.Content.ReadFromJsonAsync<ChipNoteSectionItem>())!;
        Assert.Equal(section.Draft.Markdown, saved.BodyMarkdown);
        Assert.Equal(("Ai", FakeNoteSectionGenerator.Model), (saved.Source, saved.Model));
        Assert.NotNull(saved.ReviewedAt);

        var after = await SectionAsync(chip.Id, "power");
        Assert.Null(after.Draft);
    }

    [Fact]
    public async Task Draft_of_a_written_section_is_a_suggestion_and_editing_it_counts_as_review()
    {
        var (chip, _) = await CreateChipWithDatasheetAsync();
        var mine = await SaveAsync(chip.Id, "interfaces", "Our own notes.", null);

        await _client.PostAsync($"/api/chips/{chip.Id}/note/sections/interfaces/draft", null);
        var section = await WaitForDraftAsync(chip.Id, "interfaces");

        Assert.Equal("Our own notes.", section.BodyMarkdown);
        Assert.Equal("Our own notes.", fixture.Generator.Requests.Last(r => r.PartNumber == chip.PartNumber).CurrentText);

        var edited = await _client.PutAsJsonAsync($"/api/chips/{chip.Id}/note/sections/interfaces",
            new SaveNoteSectionRequest(section.Draft!.Markdown + "\n\nChecked against the board.", mine.Version, FromDraft: true));
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var saved = (await edited.Content.ReadFromJsonAsync<ChipNoteSectionItem>())!;
        Assert.Equal("AiEdited", saved.Source);
        Assert.NotNull(saved.ReviewedAt);
        Assert.Null((await SectionAsync(chip.Id, "interfaces")).Draft);
    }

    [Fact]
    public async Task Accepting_over_text_that_changed_since_is_refused()
    {
        var (chip, _) = await CreateChipWithDatasheetAsync();
        var first = await SaveAsync(chip.Id, "gotchas", "Version one.", null);
        await _client.PostAsync($"/api/chips/{chip.Id}/note/sections/gotchas/draft", null);
        await WaitForDraftAsync(chip.Id, "gotchas");
        await SaveAsync(chip.Id, "gotchas", "Someone else's version two.", first.Version);

        var accept = await _client.PostAsJsonAsync(
            $"/api/chips/{chip.Id}/note/sections/gotchas/draft/accept", new AcceptDraftRequest(first.Version));

        Assert.Equal(HttpStatusCode.Conflict, accept.StatusCode);
        var current = (await accept.Content.ReadFromJsonAsync<ChipNoteSectionItem>())!;
        Assert.Equal("Someone else's version two.", current.BodyMarkdown);
        Assert.NotNull(current.Draft);
    }

    [Fact]
    public async Task Drafting_the_note_skips_sections_that_already_have_text()
    {
        var (chip, _) = await CreateChipWithDatasheetAsync();
        await SaveAsync(chip.Id, "overview", "Written by hand.", null);

        var response = await _client.PostAsync($"/api/chips/{chip.Id}/note/draft", null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<DraftNoteResult>())!;

        Assert.Equal(["key-specs", "power", "interfaces", "gotchas", "errata", "other"], result.QueuedSections);
        foreach (var key in result.QueuedSections)
            Assert.Equal(DraftStatuses.Ready, (await WaitForDraftAsync(chip.Id, key)).Draft!.Status);

        // Asking again queues nothing: every section has text or a draft waiting for review.
        var again = (await (await _client.PostAsync($"/api/chips/{chip.Id}/note/draft", null))
            .Content.ReadFromJsonAsync<DraftNoteResult>())!;
        Assert.Empty(again.QueuedSections);
    }

    [Fact]
    public async Task Chips_without_documents_cannot_be_drafted()
    {
        var response = await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest("Draft Co", "DR", $"DR-{Unique()}-1"));
        var chip = (await response.Content.ReadFromJsonAsync<ChipDetails>())!;

        var draft = await _client.PostAsync($"/api/chips/{chip.Id}/note/sections/power/draft", null);
        Assert.Equal(HttpStatusCode.BadRequest, draft.StatusCode);

        var note = (await _client.GetFromJsonAsync<ChipNote>($"/api/chips/{chip.Id}/note"))!;
        Assert.False(note.CanDraft);
        Assert.Contains("datasheet", note.DraftUnavailableReason);
    }

    [Fact]
    public async Task Refusals_fail_the_draft_and_failed_drafts_can_be_discarded()
    {
        var (chip, _) = await CreateChipWithDatasheetAsync(partPrefix: "REFUSE");

        await _client.PostAsync($"/api/chips/{chip.Id}/note/sections/overview/draft", null);
        var section = await WaitForDraftAsync(chip.Id, "overview");

        Assert.Equal(DraftStatuses.Failed, section.Draft!.Status);
        Assert.Contains("declined", section.Draft.Error);

        Assert.Equal(HttpStatusCode.NoContent,
            (await _client.DeleteAsync($"/api/chips/{chip.Id}/note/sections/overview/draft")).StatusCode);
        Assert.Null((await SectionAsync(chip.Id, "overview")).Draft);
    }

    [Fact]
    public async Task Ai_status_reports_drafting_available()
    {
        var status = (await _client.GetFromJsonAsync<AiStatus>("/api/ai/status"))!;
        Assert.True(status.Enabled);
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<(ChipDetails Chip, string DocNumber)> CreateChipWithDatasheetAsync(string partPrefix = "AI")
    {
        var unique = Unique();
        var partNumber = $"{partPrefix}{unique}-10";
        var docNumber = $"DS{unique[..5]}";

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(TestPdf.Create($"{partNumber} Datasheet", $"{partNumber} runs from 3.3 V {unique}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "datasheet.pdf");
        var preview = (await (await _client.PostAsync("/api/imports/pdf", content))
            .Content.ReadFromJsonAsync<PdfImportPreview>())!;

        var response = await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest(
            "Draft Co", "AI", partNumber,
            Datasheet: new NewDatasheet(preview.FileToken, preview.FileName, preview.Title, "Datasheet", docNumber, "Rev 1")));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<ChipDetails>())!, docNumber);
    }

    private async Task<ChipNoteSectionItem> SaveAsync(Guid chipId, string key, string body, uint? version)
    {
        var response = await _client.PutAsJsonAsync($"/api/chips/{chipId}/note/sections/{key}", new SaveNoteSectionRequest(body, version));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChipNoteSectionItem>())!;
    }

    private async Task<ChipNoteSectionItem> SectionAsync(Guid chipId, string key) =>
        (await _client.GetFromJsonAsync<ChipNote>($"/api/chips/{chipId}/note"))!.Sections.Single(s => s.Key == key);

    /// <summary>Drafts are written in the background; wait until this one has finished.</summary>
    private async Task<ChipNoteSectionItem> WaitForDraftAsync(Guid chipId, string key)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            var section = await SectionAsync(chipId, key);
            if (section.Draft is { IsPending: false })
                return section;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"The {key} draft didn't finish (status {section.Draft?.Status ?? "none"}).");
            await Task.Delay(100);
        }
    }
}
