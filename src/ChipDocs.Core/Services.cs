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

/// <summary>
/// Generates a summary from extracted page text. No implementation yet: an AI-backed one
/// will run as a server-side background job so the API key stays on the server.
/// </summary>
public interface ISummaryGenerator
{
    Task<GeneratedSummary> GenerateAsync(SummaryRequest request, CancellationToken ct = default);
}

public sealed record PageText(int PageNumber, string Text);

public sealed record SummaryRequest(string DocumentTitle, string? PartNumber, IReadOnlyList<PageText> Pages);

public sealed record GeneratedSummary(string BodyMarkdown, string Model);
