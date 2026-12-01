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
/// <param name="Links">Where each [[link]] in the note (and its drafts) points, keyed by the link target text.</param>
/// <param name="CanDraft">Whether AI drafting is available for this chip right now.</param>
/// <param name="DraftUnavailableReason">Why not, when <paramref name="CanDraft"/> is false.</param>
public sealed record ChipNote(
    Guid ChipId,
    string PartNumber,
    Guid TemplateId,
    string TemplateName,
    IReadOnlyList<ChipNoteSectionItem> Sections,
    IReadOnlyDictionary<string, LinkTarget> Links,
    bool CanDraft = false,
    string? DraftUnavailableReason = null);

/// <param name="InTemplate">False for sections kept from an earlier version of the template.</param>
/// <param name="Version">Null until the section has been saved for the first time.</param>
/// <param name="Model">The model that wrote the text, when it came from an AI draft.</param>
/// <param name="ReviewedAt">When someone accepted (or edited and saved) the AI draft.</param>
/// <param name="Draft">An AI draft waiting for review, if any.</param>
public sealed record ChipNoteSectionItem(
    string Key,
    string Heading,
    string? Guidance,
    bool InTemplate,
    string BodyMarkdown,
    string Source,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    uint? Version,
    string? Model = null,
    DateTimeOffset? ReviewedAt = null,
    string? ReviewedBy = null,
    NoteDraftItem? Draft = null);

/// <param name="Version">The version being edited, or null if the section had never been saved.</param>
/// <param name="FromDraft">True when the text started as the section's AI draft; saving it counts as reviewing the draft.</param>
public sealed record SaveNoteSectionRequest(string BodyMarkdown, uint? Version, bool FromDraft = false);

public static class DraftStatuses
{
    public const string Queued = "Queued";
    public const string Running = "Running";
    public const string Ready = "Ready";
    public const string Failed = "Failed";
}

/// <summary>An AI draft of a section. It isn't part of the note until someone accepts it.</summary>
/// <param name="Markdown">The draft, with citations as [[DOC#p12|p.12]] links; set when ready.</param>
/// <param name="Sources">Which documents the model was given.</param>
public sealed record NoteDraftItem(
    string Status,
    string? Markdown,
    string? Model,
    string? Error,
    string? Sources,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt)
{
    public bool IsPending => Status is DraftStatuses.Queued or DraftStatuses.Running;
}

/// <param name="Version">The section version the draft will replace (null if the section was never saved).</param>
public sealed record AcceptDraftRequest(uint? Version);

/// <param name="QueuedSections">Keys of the sections that will be drafted.</param>
public sealed record DraftNoteResult(IReadOnlyList<string> QueuedSections, string Message);

public sealed record AiStatus(bool Enabled, string? Model, string Message);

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
