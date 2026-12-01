using ChipDocs.Contracts;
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
        return app;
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
