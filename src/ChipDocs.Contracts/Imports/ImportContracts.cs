namespace ChipDocs.Contracts.Imports;

/// <summary>
/// What the API read from an uploaded PDF. Everything except the file details is a best guess
/// for the user to check before the chip is created.
/// </summary>
/// <param name="FileToken">Pass back in <c>NewDatasheet.FileToken</c> to attach this file.</param>
/// <param name="PartNumbers">Likely part numbers, most likely first.</param>
/// <param name="AlreadyImported">Set when this exact file is already in the library.</param>
public sealed record PdfImportPreview(
    string FileToken,
    string FileName,
    long SizeBytes,
    int PageCount,
    string Title,
    string DocumentType,
    string? DocNumber,
    string? Revision,
    string? Manufacturer,
    string? Family,
    IReadOnlyList<string> PartNumbers,
    AlreadyImportedDocument? AlreadyImported);

public sealed record AlreadyImportedDocument(Guid DocumentId, string Title, IReadOnlyList<string> PartNumbers);
