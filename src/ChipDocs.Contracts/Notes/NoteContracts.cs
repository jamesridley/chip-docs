namespace ChipDocs.Contracts.Notes;

public sealed record NoteTemplateListItem(Guid Id, string Name, bool IsDefault, int SectionCount, int ChipCount);

/// <param name="Markdown">The template written out in the template Markdown format (see <see cref="NoteTemplateMarkdown"/>).</param>
public sealed record NoteTemplateDetails(
    Guid Id,
    string Name,
    string? Description,
    bool IsDefault,
    string Markdown,
    IReadOnlyList<NoteTemplateSectionItem> Sections,
    uint Version);

public sealed record NoteTemplateSectionItem(string Key, string Heading, string? Guidance);

/// <param name="Version">The version that was loaded; omit when creating a template.</param>
public sealed record SaveNoteTemplateRequest(string Markdown, bool IsDefault, uint? Version = null);

/// <summary>A chip's note: the template's sections in order, then any sections the template no longer has.</summary>
/// <param name="Links">Where each [[link]] in the note points, keyed by the link target text.</param>
public sealed record ChipNote(
    Guid ChipId,
    string PartNumber,
    Guid TemplateId,
    string TemplateName,
    IReadOnlyList<ChipNoteSectionItem> Sections,
    IReadOnlyDictionary<string, LinkTarget> Links);

/// <param name="InTemplate">False for sections kept from an earlier version of the template.</param>
/// <param name="Version">Null until the section has been saved for the first time.</param>
public sealed record ChipNoteSectionItem(
    string Key,
    string Heading,
    string? Guidance,
    bool InTemplate,
    string BodyMarkdown,
    string Source,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    uint? Version);

/// <param name="Version">The version being edited, or null if the section had never been saved.</param>
public sealed record SaveNoteSectionRequest(string BodyMarkdown, uint? Version);

/// <param name="TemplateId">Null to follow the default template.</param>
public sealed record SetNoteTemplateRequest(Guid? TemplateId);

public static class LinkKinds
{
    public const string Chip = "chip";
    public const string Page = "page";
    public const string Missing = "missing";
}

/// <summary>Where a [[link]] points: a chip, a page of a document, or nothing.</summary>
public sealed record LinkTarget(
    string Kind,
    Guid? ChipId = null,
    string? PartNumber = null,
    Guid? RevisionId = null,
    string? DocumentTitle = null,
    int? Page = null);

/// <summary>A note section on another chip that links to this one.</summary>
public sealed record Backlink(Guid ChipId, string PartNumber, string SectionKey, string Heading);

public sealed record DocumentPageText(
    Guid RevisionId,
    string DocumentTitle,
    string? DocNumber,
    string Revision,
    string FileName,
    int PageNumber,
    int PageCount,
    string Text);
