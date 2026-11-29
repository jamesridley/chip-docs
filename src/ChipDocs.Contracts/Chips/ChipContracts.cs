using System.Text.Json;

namespace ChipDocs.Contracts.Chips;

/// <summary>A row in the chip list.</summary>
public sealed record ChipListItem(
    Guid Id,
    string PartNumber,
    string Manufacturer,
    string Family,
    string Lifecycle);

public sealed record ChipDetails(
    Guid Id,
    string PartNumber,
    string? Package,
    string Lifecycle,
    string Manufacturer,
    string Family,
    JsonElement? Specs,
    uint Version);

/// <summary>
/// Creates a chip. The manufacturer and family are matched by name and created if they don't exist yet.
/// </summary>
/// <param name="Lifecycle">Active, NotRecommendedForNewDesigns, EndOfLife or Unknown (default).</param>
public sealed record CreateChipRequest(
    string Manufacturer,
    string Family,
    string PartNumber,
    string? Package = null,
    string? Lifecycle = null,
    JsonElement? Specs = null);
