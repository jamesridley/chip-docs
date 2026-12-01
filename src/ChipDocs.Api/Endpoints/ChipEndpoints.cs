using System.Text.Json;
using ChipDocs.Api.Documents;
using ChipDocs.Contracts;
using ChipDocs.Contracts.Chips;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChipDocs.Api.Endpoints;

public static class ChipEndpoints
{
    private const int MaxListSize = 500;

    public static RouteGroupBuilder MapChipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/chips").WithTags("Chips");
        group.MapGet("/", ListChips);
        group.MapGet("/{id:guid}", GetChip);
        group.MapPost("/", CreateChip);
        return group;
    }

    /// <summary>Lists chips.</summary>
    /// <param name="search">A fragment of the part number, e.g. "f407".</param>
    /// <param name="manufacturerId">Only this manufacturer's chips.</param>
    /// <param name="sort">"partNumber" (default) or "recent" for newest first.</param>
    private static async Task<Ok<List<ChipListItem>>> ListChips(
        string? search, Guid? manufacturerId, string? sort, ChipDocsDbContext db, CancellationToken ct)
    {
        var query = db.Chips.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLike(search.Trim())}%";
            query = query.Where(c => EF.Functions.ILike(c.PartNumber, pattern, @"\"));
        }

        if (manufacturerId is { } mid)
        {
            query = query.Where(c => c.Family.ManufacturerId == mid);
        }

        query = string.Equals(sort, "recent", StringComparison.OrdinalIgnoreCase)
            ? query.OrderByDescending(c => c.CreatedAt)
            : query.OrderBy(c => c.PartNumber);

        var chips = await query
            .Take(MaxListSize)
            .Select(c => new ChipListItem(
                c.Id,
                c.PartNumber,
                c.Family.Manufacturer.Name,
                c.Family.Name,
                c.Package,
                c.Lifecycle.ToString(),
                c.Documents.Count,
                c.CreatedAt))
            .ToListAsync(ct);

        return TypedResults.Ok(chips);
    }

    private static async Task<Results<Ok<ChipDetails>, NotFound>> GetChip(
        Guid id, ChipDocsDbContext db, CancellationToken ct)
    {
        var chip = await db.Chips.AsNoTracking()
            .Include(c => c.Family).ThenInclude(f => f.Manufacturer)
            .Include(c => c.Documents).ThenInclude(d => d.Revisions)
            .AsSplitQuery()
            .SingleOrDefaultAsync(c => c.Id == id, ct);

        return chip is null ? TypedResults.NotFound() : TypedResults.Ok(ToDetails(chip));
    }

    private static async Task<Results<Created<ChipDetails>, ValidationProblem, Conflict<string>>> CreateChip(
        CreateChipRequest request, ChipDocsDbContext db, DatasheetImporter importer, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Manufacturer))
            errors[nameof(request.Manufacturer)] = ["Manufacturer is required."];
        if (string.IsNullOrWhiteSpace(request.Family))
            errors[nameof(request.Family)] = ["Family is required."];
        if (string.IsNullOrWhiteSpace(request.PartNumber))
            errors[nameof(request.PartNumber)] = ["Part number is required."];

        var lifecycle = ChipLifecycle.Unknown;
        if (!string.IsNullOrWhiteSpace(request.Lifecycle) &&
            (!Enum.TryParse(request.Lifecycle, ignoreCase: true, out lifecycle) || !Enum.IsDefined(lifecycle)))
        {
            errors[nameof(request.Lifecycle)] =
                [$"Lifecycle must be one of: {string.Join(", ", Vocabulary.Lifecycles)}."];
        }

        if (request.Specs is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined) })
            errors[nameof(request.Specs)] = ["Specs must be a JSON object."];

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        var partNumber = request.PartNumber.Trim().ToUpperInvariant();
        if (await db.Chips.AnyAsync(c => c.PartNumber == partNumber, ct))
            return TypedResults.Conflict($"Chip {partNumber} already exists.");

        var manufacturerName = request.Manufacturer.Trim();
        var manufacturer = await db.Manufacturers
                               .SingleOrDefaultAsync(m => EF.Functions.ILike(m.Name, EscapeLike(manufacturerName), @"\"), ct)
                           ?? db.Manufacturers.Add(new Manufacturer { Name = manufacturerName }).Entity;

        var familyName = request.Family.Trim();
        var family = await db.ChipFamilies
                         .Include(f => f.Manufacturer)
                         .SingleOrDefaultAsync(f => f.ManufacturerId == manufacturer.Id &&
                                                    EF.Functions.ILike(f.Name, EscapeLike(familyName), @"\"), ct)
                     ?? db.ChipFamilies.Add(new ChipFamily { Manufacturer = manufacturer, Name = familyName }).Entity;

        var chip = new Chip
        {
            Family = family,
            PartNumber = partNumber,
            Package = string.IsNullOrWhiteSpace(request.Package) ? null : request.Package.Trim(),
            Lifecycle = lifecycle,
            Specs = request.Specs is { ValueKind: JsonValueKind.Object } specs
                ? JsonDocument.Parse(specs.GetRawText())
                : null,
        };
        db.Chips.Add(chip);

        if (request.Datasheet is { } datasheet &&
            await importer.AttachAsync(chip, manufacturer, datasheet, ct) is { } datasheetError)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { [nameof(request.Datasheet)] = [datasheetError] });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Someone else created the same chip, manufacturer, family or document between our checks and our save.
            return TypedResults.Conflict(
                $"Chip {partNumber}, its manufacturer, family or datasheet was added by someone else at the same time. Try again.");
        }

        return TypedResults.Created($"/api/chips/{chip.Id}", ToDetails(chip));
    }

    private static ChipDetails ToDetails(Chip c) => new(
        c.Id,
        c.PartNumber,
        c.Package,
        c.Lifecycle.ToString(),
        c.Family.Manufacturer.Name,
        c.Family.Name,
        c.Specs?.RootElement.Clone(),
        c.Version,
        c.CreatedAt,
        c.Documents
            .Select(ToDocumentItem)
            .OfType<ChipDocumentItem>()
            .OrderBy(d => d.Type)
            .ThenBy(d => d.Title)
            .ToList());

    /// <summary>Shows the current revision, or the newest if none is marked current.</summary>
    private static ChipDocumentItem? ToDocumentItem(Document d)
    {
        var revision = d.Revisions.FirstOrDefault(r => r.IsCurrent)
                       ?? d.Revisions.OrderByDescending(r => r.CreatedAt).FirstOrDefault();
        return revision is null
            ? null
            : new ChipDocumentItem(
                d.Id, revision.Id, d.Title, d.Type.ToString(), d.DocNumber, revision.Revision,
                revision.OriginalFileName, revision.PageCount, revision.SizeBytes);
    }

    /// <summary>Escapes LIKE wildcards so user input is matched literally.</summary>
    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
