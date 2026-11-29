using System.Text.Json;
using ChipDocs.Contracts.Chips;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChipDocs.Api.Endpoints;

public static class ChipEndpoints
{
    private const int MaxListSize = 200;

    public static RouteGroupBuilder MapChipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/chips").WithTags("Chips");
        group.MapGet("/", ListChips);
        group.MapGet("/{id:guid}", GetChip);
        group.MapPost("/", CreateChip);
        return group;
    }

    /// <summary>Lists chips, optionally filtered by a fragment of the part number ("f407").</summary>
    private static async Task<Ok<List<ChipListItem>>> ListChips(
        string? search, ChipDocsDbContext db, CancellationToken ct)
    {
        var query = db.Chips.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLike(search.Trim())}%";
            query = query.Where(c => EF.Functions.ILike(c.PartNumber, pattern, @"\"));
        }

        var chips = await query
            .OrderBy(c => c.PartNumber)
            .Take(MaxListSize)
            .Select(c => new ChipListItem(
                c.Id, c.PartNumber, c.Family.Manufacturer.Name, c.Family.Name, c.Lifecycle.ToString()))
            .ToListAsync(ct);

        return TypedResults.Ok(chips);
    }

    private static async Task<Results<Ok<ChipDetails>, NotFound>> GetChip(
        Guid id, ChipDocsDbContext db, CancellationToken ct)
    {
        var chip = await db.Chips.AsNoTracking()
            .Include(c => c.Family).ThenInclude(f => f.Manufacturer)
            .SingleOrDefaultAsync(c => c.Id == id, ct);

        return chip is null ? TypedResults.NotFound() : TypedResults.Ok(ToDetails(chip));
    }

    private static async Task<Results<Created<ChipDetails>, ValidationProblem, Conflict<string>>> CreateChip(
        CreateChipRequest request, ChipDocsDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Manufacturer))
            errors[nameof(request.Manufacturer)] = ["Manufacturer is required."];
        if (string.IsNullOrWhiteSpace(request.Family))
            errors[nameof(request.Family)] = ["Family is required."];
        if (string.IsNullOrWhiteSpace(request.PartNumber))
            errors[nameof(request.PartNumber)] = ["Part number is required."];

        var lifecycle = ChipLifecycle.Unknown;
        if (request.Lifecycle is not null &&
            (!Enum.TryParse(request.Lifecycle, ignoreCase: true, out lifecycle) || !Enum.IsDefined(lifecycle)))
        {
            errors[nameof(request.Lifecycle)] =
                [$"Lifecycle must be one of: {string.Join(", ", Enum.GetNames<ChipLifecycle>())}."];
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

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Someone else created the same chip, manufacturer or family between our check and our save.
            return TypedResults.Conflict($"Chip {partNumber} (or its manufacturer/family) was created by someone else at the same time. Try again.");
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
        c.Version);

    /// <summary>Escapes LIKE wildcards so user input is matched literally.</summary>
    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
