using System.Text.Json;

namespace ChipDocs.Contracts.Chips;

/// <summary>A row in the chip library table.</summary>
public sealed record ChipListItem(
    Guid Id,
    string PartNumber,
    string Manufacturer,
    string Family,
    string? Package,
    string Lifecycle,
    int DocumentCount,
    DateTimeOffset AddedAt);

public sealed record ChipDetails(
    Guid Id,
    string PartNumber,
    string? Package,
    string Lifecycle,
    string Manufacturer,
    string Family,
    JsonElement? Specs,
    uint Version,
    DateTimeOffset AddedAt,
    IReadOnlyList<ChipDocumentItem> Documents);

/// <summary>A document linked to a chip, showing its current (or latest) revision.</summary>
public sealed record ChipDocumentItem(
    Guid DocumentId,
    Guid RevisionId,
    string Title,
    string Type,
    string? DocNumber,
    string Revision,
    string FileName,
    int PageCount,
    long SizeBytes);

/// <summary>
/// Creates a chip. The manufacturer and family are matched by name and created if they don't exist yet.
/// </summary>
/// <param name="Lifecycle">One of <see cref="Vocabulary.Lifecycles"/>; Unknown when omitted.</param>
/// <param name="Datasheet">A PDF uploaded with <c>POST /api/imports/pdf</c> to attach to the new chip.</param>
public sealed record CreateChipRequest(
    string Manufacturer,
    string Family,
    string PartNumber,
    string? Package = null,
    string? Lifecycle = null,
    JsonElement? Specs = null,
    NewDatasheet? Datasheet = null);

/// <param name="FileToken">The <c>FileToken</c> returned by the PDF import.</param>
/// <param name="Type">One of <see cref="Vocabulary.DocumentTypes"/>.</param>
public sealed record NewDatasheet(
    string FileToken,
    string FileName,
    string Title,
    string Type,
    string? DocNumber = null,
    string? Revision = null);
