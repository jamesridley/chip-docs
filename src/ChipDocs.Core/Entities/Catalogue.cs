using System.Text.Json;

namespace ChipDocs.Core.Entities;

public class Manufacturer : AuditableEntity
{
    public required string Name { get; set; }
    public string? Website { get; set; }

    public List<ChipFamily> Families { get; } = [];
    public List<Document> Documents { get; } = [];
}

public class ChipFamily : AuditableEntity
{
    public Guid ManufacturerId { get; set; }
    public Manufacturer Manufacturer { get; set; } = null!;

    public required string Name { get; set; }
    public string? Description { get; set; }

    public List<Chip> Chips { get; } = [];
}

public class Chip : AuditableEntity
{
    public Guid FamilyId { get; set; }
    public ChipFamily Family { get; set; } = null!;

    /// <summary>Stored upper-case, e.g. STM32F407VGT6.</summary>
    public required string PartNumber { get; set; }
    public string? Package { get; set; }
    public ChipLifecycle Lifecycle { get; set; } = ChipLifecycle.Unknown;

    /// <summary>
    /// Free-form key specs (core, clock, memory, voltage...). Stored as JSONB because
    /// the useful fields differ between an MCU, a PMIC and a sensor.
    /// </summary>
    public JsonDocument? Specs { get; set; }

    /// <summary>The template this chip's note follows; null means the default template.</summary>
    public Guid? NoteTemplateId { get; set; }
    public NoteTemplate? NoteTemplate { get; set; }
    public List<ChipNoteSection> NoteSections { get; } = [];

    public List<Document> Documents { get; } = [];
    public List<Tag> Tags { get; } = [];
    public List<Erratum> Errata { get; } = [];
    public List<Note> Notes { get; } = [];
    public List<Summary> Summaries { get; } = [];
}

public class Tag : AuditableEntity
{
    public required string Name { get; set; }

    public List<Chip> Chips { get; } = [];
    public List<Document> Documents { get; } = [];
}
