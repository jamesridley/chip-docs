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
