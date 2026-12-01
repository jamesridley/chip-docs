using ChipDocs.Api.Documents;
using ChipDocs.Contracts.Imports;
using ChipDocs.Core;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ChipDocs.Api.Endpoints;

public static class ImportEndpoints
{
    public static RouteGroupBuilder MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/imports").WithTags("Imports");

        // Called by the desktop app, not a browser form, so there's no antiforgery token.
        group.MapPost("/pdf", ImportPdf).DisableAntiforgery();
        return group;
    }

    /// <summary>
    /// Stores an uploaded PDF and returns what could be read from it. Nothing is added to the library
    /// until the chip is created with the returned file token.
    /// </summary>
    private static async Task<Results<Ok<PdfImportPreview>, ValidationProblem>> ImportPdf(
        IFormFile file, IFileStore store, PdfTextExtractor extractor, ChipDocsDbContext db, CancellationToken ct)
    {
        if (file.Length == 0)
        {
            return FileError("The file is empty.");
        }

        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(file.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            return FileError("Only PDF files can be imported.");
        }

        StoredFile stored;
        await using (var upload = file.OpenReadStream())
        {
            stored = await store.SaveAsync(upload, ".pdf", ct);
        }

        var existing = await db.DocumentRevisions
            .Where(r => r.Sha256 == stored.Sha256)
            .Select(r => new AlreadyImportedDocument(
                r.DocumentId, r.Document.Title, r.Document.Chips.Select(c => c.PartNumber).ToList()))
            .FirstOrDefaultAsync(ct);

        PdfExtraction pdf;
        try
        {
            await using var saved = await store.OpenReadAsync(stored.StoragePath, ct);
            pdf = extractor.Extract(saved);
        }
        catch (InvalidPdfException)
        {
            if (existing is null)
            {
                await store.DeleteAsync(stored.StoragePath, ct);
            }

            return FileError("The file isn't a readable PDF. It may be damaged or password-protected.");
        }

        var manufacturers = await db.Manufacturers.Select(m => m.Name).ToListAsync(ct);
        var families = (await db.ChipFamilies
                .Select(f => new { Manufacturer = f.Manufacturer.Name, f.Name })
                .ToListAsync(ct))
            .Select(f => (f.Manufacturer, f.Name));

        var fileName = Path.GetFileName(file.FileName);
        var detected = DatasheetMetadataDetector.Detect(pdf, fileName, manufacturers, families);

        return TypedResults.Ok(new PdfImportPreview(
            stored.StoragePath,
            fileName,
            stored.SizeBytes,
            pdf.PageCount,
            detected.Title,
            detected.Type.ToString(),
            detected.DocNumber,
            detected.Revision,
            detected.Manufacturer,
            detected.Family,
            detected.PartNumbers,
            existing));
    }

    private static ValidationProblem FileError(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [message] });
}
