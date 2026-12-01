using ChipDocs.Contracts;
using ChipDocs.Contracts.Notes;
using ChipDocs.Core;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ChipDocs.Api.Endpoints;

public static class LibraryEndpoints
{
    public static IEndpointRouteBuilder MapLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/manufacturers", ListManufacturers).WithTags("Manufacturers");
        app.MapGet("/api/document-revisions/{id:guid}/file", GetRevisionFile).WithTags("Documents");
        app.MapGet("/api/document-revisions/{id:guid}/pages/{page:int}", GetPageText).WithTags("Documents");
        return app;
    }

    /// <summary>The extracted text of one page, for the page view that [[DOC#p12]] links open.</summary>
    private static async Task<Results<Ok<DocumentPageText>, NotFound>> GetPageText(
        Guid id, int page, ChipDocsDbContext db, CancellationToken ct)
    {
        var revision = await db.DocumentRevisions
            .Where(r => r.Id == id)
            .Select(r => new { r.Document.Title, r.Document.DocNumber, r.Revision, r.OriginalFileName, r.PageCount })
            .SingleOrDefaultAsync(ct);
        var text = await db.DocumentPages
            .Where(p => p.DocumentRevisionId == id && p.PageNumber == page)
            .Select(p => p.Text)
            .SingleOrDefaultAsync(ct);

        return revision is null || text is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new DocumentPageText(
                id, revision.Title, revision.DocNumber, revision.Revision, revision.OriginalFileName,
                page, revision.PageCount, text));
    }

    private static async Task<Ok<List<ManufacturerListItem>>> ListManufacturers(ChipDocsDbContext db, CancellationToken ct)
    {
        var manufacturers = await db.Manufacturers
            .OrderBy(m => m.Name)
            .Select(m => new ManufacturerListItem(m.Id, m.Name, m.Families.SelectMany(f => f.Chips).Count()))
            .ToListAsync(ct);
        return TypedResults.Ok(manufacturers);
    }

    /// <summary>Downloads the PDF for one document revision.</summary>
    private static async Task<Results<FileStreamHttpResult, NotFound>> GetRevisionFile(
        Guid id, ChipDocsDbContext db, IFileStore store, CancellationToken ct)
    {
        var revision = await db.DocumentRevisions
            .Where(r => r.Id == id)
            .Select(r => new { r.StoragePath, r.OriginalFileName })
            .SingleOrDefaultAsync(ct);
        if (revision is null)
        {
            return TypedResults.NotFound();
        }

        try
        {
            var stream = await store.OpenReadAsync(revision.StoragePath, ct);
            return TypedResults.File(stream, "application/pdf", revision.OriginalFileName);
        }
        catch (FileNotFoundException)
        {
            // The database row survived but the file didn't (e.g. restored one backup without the other).
            return TypedResults.NotFound();
        }
    }
}
