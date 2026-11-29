namespace ChipDocs.Core.Entities;

/// <summary>
/// A summary of a document revision, or "key facts" for a chip. Exactly one target is set.
/// AI-written summaries stay unreviewed until a person signs them off.
/// </summary>
public class Summary : AuditableEntity
{
    public Guid? ChipId { get; set; }
    public Chip? Chip { get; set; }

    public Guid? DocumentRevisionId { get; set; }
    public DocumentRevision? DocumentRevision { get; set; }

    public required string BodyMarkdown { get; set; }

    public SummarySource Source { get; set; } = SummarySource.Manual;

    /// <summary>Model that generated the text, when <see cref="Source"/> is AI.</summary>
    public string? Model { get; set; }
    public DateTimeOffset? GeneratedAt { get; set; }

    public string? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}

/// <summary>A developer's note, optionally pinned to a page or section of a document.</summary>
public class Note : AuditableEntity
{
    public Guid? ChipId { get; set; }
    public Chip? Chip { get; set; }

    public Guid? DocumentRevisionId { get; set; }
    public DocumentRevision? DocumentRevision { get; set; }

    public int? PageNumber { get; set; }

    /// <summary>e.g. "§28.3".</summary>
    public string? Section { get; set; }

    public required string BodyMarkdown { get; set; }
}

public class Erratum : AuditableEntity
{
    public Guid ChipId { get; set; }
    public Chip Chip { get; set; } = null!;

    /// <summary>The errata sheet this came from, if any.</summary>
    public Guid? SourceRevisionId { get; set; }
    public DocumentRevision? SourceRevision { get; set; }

    /// <summary>The manufacturer's identifier, e.g. "2.1.8".</summary>
    public string? Reference { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }

    /// <summary>Silicon revisions affected, e.g. ["A", "Z"].</summary>
    public List<string> AffectedSiliconRevisions { get; set; } = [];
    public string? Workaround { get; set; }
}
