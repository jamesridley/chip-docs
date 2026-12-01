namespace ChipDocs.Core;

/// <summary>Who is making the current change; used to fill the audit columns.</summary>
public interface ICurrentUser
{
    /// <summary>Null until sign-in is added, or for background jobs.</summary>
    string? UserId { get; }
}

/// <summary>
/// Stores uploaded files by content hash: a stored file's name (without extension) is its SHA-256.
/// Local disk for now; swap for blob storage later.
/// </summary>
public interface IFileStore
{
    /// <summary>Saves the stream. Saving identical content twice returns the same path.</summary>
    Task<StoredFile> SaveAsync(Stream content, string fileExtension, CancellationToken ct = default);

    Task<Stream> OpenReadAsync(string storagePath, CancellationToken ct = default);

    Task DeleteAsync(string storagePath, CancellationToken ct = default);
}

public sealed record StoredFile(string StoragePath, string Sha256, long SizeBytes);

public sealed record PageText(int PageNumber, string Text);

/// <summary>
/// Writes one note section from a chip's documents, with citations. Runs on the server in a
/// background job, so the API key never leaves it. The Claude implementation lives in the API project.
/// </summary>
public interface INoteSectionGenerator
{
    Task<GeneratedSection> GenerateAsync(SectionGenerationRequest request, CancellationToken ct = default);
}

/// <param name="CurrentText">The section's existing text, for a suggested replacement; null when empty.</param>
public sealed record SectionGenerationRequest(
    string PartNumber,
    string Manufacturer,
    string Family,
    string Heading,
    string? Guidance,
    string? CurrentText,
    IReadOnlyList<SourceDocument> Documents);

/// <summary>A document given to the model, in the order cited by <see cref="PageCitation.DocumentIndex"/>.</summary>
/// <param name="LinkName">How the note links to it: the doc number, or the title.</param>
public sealed record SourceDocument(Guid RevisionId, string LinkName, string Title, SourceContent Content);

public abstract record SourceContent;

/// <summary>The whole PDF, so the model also sees tables and figures. Citations give page numbers.</summary>
public sealed record PdfContent(byte[] Bytes, int PageCount) : SourceContent;

/// <summary>Selected pages as text, for documents too big to send whole. Citations give the page's position here.</summary>
public sealed record PagesContent(IReadOnlyList<PageText> Pages) : SourceContent;

/// <param name="Refusal">Set when the model declined; <see cref="Parts"/> is then empty.</param>
public sealed record GeneratedSection(
    IReadOnlyList<GeneratedPart> Parts,
    string Model,
    GenerationUsage Usage,
    string? Refusal = null);

/// <summary>A run of Markdown text and the pages it was drawn from.</summary>
public sealed record GeneratedPart(string Text, IReadOnlyList<PageCitation> Citations);

/// <summary>Pages are 1-based and inclusive.</summary>
public sealed record PageCitation(int DocumentIndex, int StartPage, int EndPage);

public sealed record GenerationUsage(long InputTokens, long OutputTokens, long CacheReadTokens, long CacheWriteTokens);
