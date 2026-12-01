using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Imports;
using ChipDocs.Contracts.Notes;
using ChipDocs.Tests.Infrastructure;

namespace ChipDocs.Tests;

[Collection(ApiCollection.Name)]
public sealed class NoteEndpointsTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task New_chip_note_follows_the_default_template()
    {
        var chip = await CreateChipAsync();

        var note = await _client.GetFromJsonAsync<ChipNote>($"/api/chips/{chip.Id}/note");

        Assert.Equal("Default", note!.TemplateName);
        Assert.Equal(["overview", "key-specs", "power", "interfaces", "gotchas", "errata", "other"],
            note.Sections.Select(s => s.Key));
        Assert.All(note.Sections, s => Assert.True(s.InTemplate && s.BodyMarkdown == "" && s.Version is null));
        Assert.NotNull(note.Sections[0].Guidance);
    }

    [Fact]
    public async Task Section_saves_are_checked_against_the_version_that_was_edited()
    {
        var chip = await CreateChipAsync();
        var url = $"/api/chips/{chip.Id}/note/sections/gotchas";

        var first = await SaveAsync(url, "Boot pins float.", version: null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var saved = (await first.Content.ReadFromJsonAsync<ChipNoteSectionItem>())!;
        Assert.Equal("Boot pins float.", saved.BodyMarkdown);
        Assert.NotNull(saved.Version);

        // Someone else saves on top of the same version...
        var theirs = await SaveAsync(url, "Boot pins float; add pull-downs.", saved.Version);
        Assert.Equal(HttpStatusCode.OK, theirs.StatusCode);

        // ...so a save based on the old version is refused, and the reply carries their text.
        var stale = await SaveAsync(url, "My edit from the old version.", saved.Version);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var current = (await stale.Content.ReadFromJsonAsync<ChipNoteSectionItem>())!;
        Assert.Equal("Boot pins float; add pull-downs.", current.BodyMarkdown);

        // Saving again against their version works.
        var retry = await SaveAsync(url, "Merged text.", current.Version);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task Switching_templates_keeps_text_from_sections_the_new_template_lacks()
    {
        var chip = await CreateChipAsync();
        await SaveAsync($"/api/chips/{chip.Id}/note/sections/gotchas", "Keep me.", version: null);
        var sensor = await CreateTemplateAsync($"""
            # Sensor {Unique()}
            ## Overview {"{#overview}"}
            What it measures.
            ## Calibration {"{#calibration}"}
            How we calibrate it.
            """);

        var response = await _client.PutAsJsonAsync($"/api/chips/{chip.Id}/note/template", new SetNoteTemplateRequest(sensor.Id));
        var note = (await response.Content.ReadFromJsonAsync<ChipNote>())!;

        Assert.Equal(sensor.Name, note.TemplateName);
        Assert.Equal(["overview", "calibration", "gotchas"], note.Sections.Select(s => s.Key));
        var kept = note.Sections[2];
        Assert.False(kept.InTemplate);
        Assert.Equal(("Gotchas", "Keep me."), (kept.Heading, kept.BodyMarkdown));
    }

    [Fact]
    public async Task Templates_are_edited_as_markdown_with_concurrency_and_one_default()
    {
        var template = await CreateTemplateAsync($"# Module {Unique()}\n## Pinout\nPins we use.");
        Assert.Contains("## Pinout {#pinout}", template.Markdown);

        // Renaming the heading keeps the key that was written out.
        var renamed = template.Markdown.Replace("## Pinout", "## Pins & pinout");
        var update = await _client.PutAsJsonAsync($"/api/note-templates/{template.Id}",
            new SaveNoteTemplateRequest(renamed, false, template.Version));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = (await update.Content.ReadFromJsonAsync<NoteTemplateDetails>())!;
        Assert.Equal(("pinout", "Pins & pinout"), (updated.Sections[0].Key, updated.Sections[0].Heading));

        // A save based on the old version is refused.
        var stale = await _client.PutAsJsonAsync($"/api/note-templates/{template.Id}",
            new SaveNoteTemplateRequest(template.Markdown, false, template.Version));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // Bad Markdown comes back as a readable error.
        var bad = await _client.PutAsJsonAsync($"/api/note-templates/{template.Id}",
            new SaveNoteTemplateRequest("no heading here", false, updated.Version));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        // The default template can't be deleted or un-defaulted; others can be deleted.
        var templates = await _client.GetFromJsonAsync<List<NoteTemplateListItem>>("/api/note-templates");
        var defaultTemplate = Assert.Single(templates!, t => t.IsDefault);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.DeleteAsync($"/api/note-templates/{defaultTemplate.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/note-templates/{template.Id}")).StatusCode);
    }

    [Fact]
    public async Task Making_a_template_the_default_moves_the_default()
    {
        var original = (await _client.GetFromJsonAsync<List<NoteTemplateListItem>>("/api/note-templates"))!.Single(t => t.IsDefault);
        var replacement = await CreateTemplateAsync($"# Team default {Unique()}\n## Summary\nx", isDefault: true);

        var templates = (await _client.GetFromJsonAsync<List<NoteTemplateListItem>>("/api/note-templates"))!;
        Assert.Equal(replacement.Id, Assert.Single(templates, t => t.IsDefault).Id);

        // Put the original back so other tests see the starter template.
        var originalDetails = (await _client.GetFromJsonAsync<NoteTemplateDetails>($"/api/note-templates/{original.Id}"))!;
        var restore = await _client.PutAsJsonAsync($"/api/note-templates/{original.Id}",
            new SaveNoteTemplateRequest(originalDetails.Markdown, true, originalDetails.Version));
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/note-templates/{replacement.Id}")).StatusCode);
    }

    [Fact]
    public async Task Links_resolve_to_chips_and_document_pages_and_show_up_as_backlinks()
    {
        var unique = Unique();
        var docNumber = $"TN{unique[..4]}";
        var target = await CreateChipWithDocumentAsync($"LK{unique}20", docNumber);
        var source = await CreateChipAsync();

        var body = $"Pairs with [[{target.PartNumber}]]. Timing on [[{docNumber}#p2|page two]]. Unknown: [[NOPE-{unique}]].";
        await SaveAsync($"/api/chips/{source.Id}/note/sections/interfaces", body, version: null);

        var note = (await _client.GetFromJsonAsync<ChipNote>($"/api/chips/{source.Id}/note"))!;
        Assert.Equal(LinkKinds.Chip, note.Links[target.PartNumber].Kind);
        Assert.Equal(target.Id, note.Links[target.PartNumber].ChipId);
        var page = note.Links[$"{docNumber}#p2"];
        Assert.Equal((LinkKinds.Page, 2), (page.Kind, page.Page));
        Assert.Equal(LinkKinds.Missing, note.Links[$"NOPE-{unique}"].Kind);

        // The page view shows that page's text.
        var pageText = (await _client.GetFromJsonAsync<DocumentPageText>(
            $"/api/document-revisions/{page.RevisionId}/pages/2"))!;
        Assert.Contains("pin descriptions", pageText.Text);
        Assert.Equal(2, pageText.PageCount);

        // Links typed while editing resolve too.
        var typed = (await _client.GetFromJsonAsync<LinkTarget>(
            $"/api/links/resolve?target={Uri.EscapeDataString(target.PartNumber.ToLowerInvariant())}"))!;
        Assert.Equal(target.Id, typed.ChipId);

        var backlinks = (await _client.GetFromJsonAsync<List<Backlink>>($"/api/chips/{target.Id}/backlinks"))!;
        var backlink = Assert.Single(backlinks);
        Assert.Equal((source.Id, "interfaces", "Interfaces"), (backlink.ChipId, backlink.SectionKey, backlink.Heading));
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<ChipDetails> CreateChipAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/chips",
            new CreateChipRequest("Notes Test Co", "NT", $"NT-{Unique()}-10"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChipDetails>())!;
    }

    private async Task<ChipDetails> CreateChipWithDocumentAsync(string partNumber, string docNumber)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(TestPdf.Create($"{partNumber} Datasheet", $"{partNumber} {Unique()}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "datasheet.pdf");
        var preview = (await (await _client.PostAsync("/api/imports/pdf", content))
            .Content.ReadFromJsonAsync<PdfImportPreview>())!;

        var response = await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest(
            "Notes Test Co", "LK", partNumber,
            Datasheet: new NewDatasheet(preview.FileToken, preview.FileName, preview.Title, "Datasheet", docNumber, "Rev 1")));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChipDetails>())!;
    }

    private async Task<NoteTemplateDetails> CreateTemplateAsync(string markdown, bool isDefault = false)
    {
        var response = await _client.PostAsJsonAsync("/api/note-templates", new SaveNoteTemplateRequest(markdown, isDefault));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NoteTemplateDetails>())!;
    }

    private Task<HttpResponseMessage> SaveAsync(string url, string body, uint? version) =>
        _client.PutAsJsonAsync(url, new SaveNoteSectionRequest(body, version));
}
