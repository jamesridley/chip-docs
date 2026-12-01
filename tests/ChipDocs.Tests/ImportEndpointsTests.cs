using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChipDocs.Contracts;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Imports;
using ChipDocs.Data;
using ChipDocs.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChipDocs.Tests;

[Collection(ApiCollection.Name)]
public sealed class ImportEndpointsTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Imported_pdf_is_read_and_can_be_attached_to_a_new_chip()
    {
        var unique = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var partNumber = $"ZX-{unique}42Q";
        var pdf = TestPdf.Create(
            $"{partNumber} Radar Module User Manual",
            $"{partNumber} Radar Module User Manual Version V2.1.0",
            $"The {partNumber} is a 24 GHz radar module.",
            "Copyright 2024 Shenzhen Ai-Thinker Technology Co., Ltd All Rights Reserved");

        var preview = await ImportAsync(pdf, "zx_user_manual.pdf");

        Assert.Equal(2, preview.PageCount);
        Assert.Equal(pdf.Length, preview.SizeBytes);
        Assert.Equal($"{partNumber} Radar Module User Manual", preview.Title);
        Assert.Equal("UserGuide", preview.DocumentType);
        Assert.Equal("V2.1.0", preview.Revision);
        Assert.Equal("Ai-Thinker", preview.Manufacturer);
        Assert.Equal(partNumber, preview.PartNumbers[0]);
        Assert.Null(preview.AlreadyImported);

        var created = await CreateAsync(partNumber, preview);

        var document = Assert.Single(created.Documents);
        Assert.Equal(preview.Title, document.Title);
        Assert.Equal("V2.1.0", document.Revision);
        Assert.Equal(2, document.PageCount);
        Assert.Equal("zx_user_manual.pdf", document.FileName);

        // The stored file downloads byte for byte.
        var download = await _client.GetByteArrayAsync($"/api/document-revisions/{document.RevisionId}/file");
        Assert.Equal(pdf, download);

        // Its text is stored per page for search.
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();
        var pages = await db.DocumentPages.Where(p => p.DocumentRevisionId == document.RevisionId)
            .OrderBy(p => p.PageNumber).ToListAsync();
        Assert.Equal([1, 2], pages.Select(p => p.PageNumber));
        Assert.Contains("24 GHz radar module", pages[0].Text);

        // The list shows the document count, and the manufacturer filter finds it.
        var manufacturers = await _client.GetFromJsonAsync<List<ManufacturerListItem>>("/api/manufacturers");
        var aiThinker = Assert.Single(manufacturers!, m => m.Name == "Ai-Thinker");
        var chips = await _client.GetFromJsonAsync<List<ChipListItem>>($"/api/chips?manufacturerId={aiThinker.Id}");
        var row = Assert.Single(chips!, c => c.Id == created.Id);
        Assert.Equal(1, row.DocumentCount);
    }

    [Fact]
    public async Task Same_pdf_imported_again_is_linked_not_duplicated()
    {
        var unique = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var pdf = TestPdf.Create($"QM{unique}10 Datasheet", $"QM{unique}10 and QM{unique}20 datasheet");

        var first = await ImportAsync(pdf, "qm_datasheet.pdf");
        var chipA = await CreateAsync($"QM{unique}10", first);

        var second = await ImportAsync(pdf, "qm_datasheet_copy.pdf");
        Assert.NotNull(second.AlreadyImported);
        Assert.Contains(chipA.PartNumber, second.AlreadyImported.PartNumbers);

        var chipB = await CreateAsync($"QM{unique}20", second);

        Assert.Equal(chipA.Documents.Single().DocumentId, chipB.Documents.Single().DocumentId);
        Assert.Equal(chipA.Documents.Single().RevisionId, chipB.Documents.Single().RevisionId);
    }

    [Fact]
    public async Task Non_pdf_files_are_rejected()
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent("just some text"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "notes.pdf");

        var response = await _client.PostAsync("/api/imports/pdf", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Made_up_file_token_is_rejected()
    {
        var response = await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest(
            "Acme", "AC1", $"AC1-{Guid.NewGuid():N}"[..12],
            Datasheet: new NewDatasheet("../../appsettings.json", "x.pdf", "X", "Datasheet")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<PdfImportPreview> ImportAsync(byte[] pdf, string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", fileName);

        var response = await _client.PostAsync("/api/imports/pdf", content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PdfImportPreview>())!;
    }

    private async Task<ChipDetails> CreateAsync(string partNumber, PdfImportPreview preview)
    {
        var response = await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest(
            preview.Manufacturer ?? "Unknown maker",
            preview.Family ?? partNumber,
            partNumber,
            Datasheet: new NewDatasheet(
                preview.FileToken, preview.FileName, preview.Title, preview.DocumentType,
                preview.DocNumber, preview.Revision)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChipDetails>())!;
    }
}
