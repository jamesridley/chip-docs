namespace ChipDocs.Core.Entities;

/// <summary>
/// The sections every chip note is made of, e.g. Overview, Power &amp; supply, Gotchas.
/// Exactly one template is the default; chips without their own template use it.
/// </summary>
public class NoteTemplate : AuditableEntity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool IsDefault { get; set; }

    public List<NoteTemplateSection> Sections { get; } = [];
    public List<Chip> Chips { get; } = [];
}

public class NoteTemplateSection
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TemplateId { get; set; }
    public NoteTemplate Template { get; set; } = null!;

    /// <summary>Stable identifier, e.g. "power". Chip note sections are matched to it, so renaming the heading is safe.</summary>
    public required string Key { get; set; }
    public required string Heading { get; set; }

    /// <summary>What belongs in the section: the hint shown when it's empty, and later the AI's instruction.</summary>
    public string? Guidance { get; set; }
    public int SortOrder { get; set; }
}

public enum DraftStatus
{
    Queued,
    Running,
    Ready,
    Failed,
}

/// <summary>
/// An AI-written draft of one note section, waiting for review. It never changes the note by itself:
/// someone accepts it (or edits and saves it) to make it the section's text, or discards it.
/// Kept in its own table so background updates don't touch the section's row version.
/// </summary>
public class NoteSectionDraft : AuditableEntity
{
    public Guid ChipId { get; set; }
    public Chip Chip { get; set; } = null!;

    public required string SectionKey { get; set; }
    public DraftStatus Status { get; set; } = DraftStatus.Queued;

    /// <summary>The draft, with citations written as [[DOC#p12|p.12]] links.</summary>
    public string? Markdown { get; set; }
    public string? Model { get; set; }
    public string? Error { get; set; }

    /// <summary>Which documents were given to the model, e.g. "DS8626 (PDF, 203 pages)".</summary>
    public string? Sources { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public long CacheWriteTokens { get; set; }
}

/// <summary>One section of one chip's note, in Markdown.</summary>
public class ChipNoteSection : AuditableEntity
{
    public Guid ChipId { get; set; }
    public Chip Chip { get; set; } = null!;

    /// <summary>Matches <see cref="NoteTemplateSection.Key"/>. Kept even if the template drops the section.</summary>
    public required string SectionKey { get; set; }

    /// <summary>The heading when last saved, shown if the section is no longer in the template.</summary>
    public required string Heading { get; set; }

    public string BodyMarkdown { get; set; } = "";

    public NoteSource Source { get; set; } = NoteSource.Manual;

    /// <summary>Model that wrote the text, when AI was involved.</summary>
    public string? Model { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}
