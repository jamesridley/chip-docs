namespace ChipDocs.Core.Entities;

/// <summary>A document as the manufacturer names it, e.g. RM0090 "STM32F4 reference manual".</summary>
public class Document : AuditableEntity
{
    public Guid ManufacturerId { get; set; }
    public Manufacturer Manufacturer { get; set; } = null!;

    public DocumentType Type { get; set; }
    public required string Title { get; set; }

    /// <summary>The manufacturer's document number, e.g. RM0090, DS8626, ES0182.</summary>
    public string? DocNumber { get; set; }

    public List<DocumentRevision> Revisions { get; } = [];
    public List<Chip> Chips { get; } = [];
    public List<Tag> Tags { get; } = [];
}

/// <summary>One uploaded PDF: a specific revision of a <see cref="Document"/>.</summary>
public class DocumentRevision : AuditableEntity
{
    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;

    /// <summary>As printed on the document, e.g. "Rev 19".</summary>
    public required string Revision { get; set; }
    public DateOnly? PublishedOn { get; set; }
    public string? SourceUrl { get; set; }

    /// <summary>Only one revision per document can be current.</summary>
    public bool IsCurrent { get; set; }

    public required string OriginalFileName { get; set; }

    /// <summary>Path relative to the file store root, as returned by <c>IFileStore</c>.</summary>
    public required string StoragePath { get; set; }

    /// <summary>Lower-case hex SHA-256 of the file; unique, so the same PDF can't be imported twice.</summary>
    public required string Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public int PageCount { get; set; }

    public List<DocumentPage> Pages { get; } = [];
    public List<Summary> Summaries { get; } = [];
}

/// <summary>
/// Extracted text of one PDF page. Kept per page so search results and AI summaries
/// can point at a page number. Has a generated full-text search column (see the Data project).
/// </summary>
public class DocumentPage
{
    public Guid DocumentRevisionId { get; set; }
    public DocumentRevision DocumentRevision { get; set; } = null!;

    public int PageNumber { get; set; }
    public string Text { get; set; } = "";
}
