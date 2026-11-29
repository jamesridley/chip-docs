namespace ChipDocs.Core.Entities;

/// <summary>
/// Base for every editable table: a time-ordered GUID key, who/when audit columns,
/// and a row version so two people editing the same row can't silently overwrite each other.
/// </summary>
public abstract class AuditableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// Mapped to Postgres's <c>xmin</c> system column. Saving changes made from a stale copy
    /// throws <c>DbUpdateConcurrencyException</c>.
    /// </summary>
    public uint Version { get; set; }
}
