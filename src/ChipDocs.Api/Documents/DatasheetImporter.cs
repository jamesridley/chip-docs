using System.Security.Cryptography;
using ChipDocs.Contracts;
using ChipDocs.Contracts.Chips;
using ChipDocs.Core;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.EntityFrameworkCore;

namespace ChipDocs.Api.Documents;

/// <summary>
/// Attaches an uploaded PDF to a chip: links the existing document if the same file is already
/// in the library, otherwise creates the document/revision and stores its text page by page.
/// </summary>
public sealed class DatasheetImporter(ChipDocsDbContext db, IFileStore store, PdfTextExtractor extractor)
{
    private const string UnspecifiedRevision = "Unspecified";

    /// <returns>An error message for the user, or null on success. Nothing is saved here.</returns>
    public async Task<string?> AttachAsync(Chip chip, Manufacturer manufacturer, NewDatasheet request, CancellationToken ct)
    {
        if (!Enum.TryParse<DocumentType>(request.Type, ignoreCase: true, out var type) || !Enum.IsDefined(type))
        {
            return $"Document type must be one of: {string.Join(", ", Vocabulary.DocumentTypes)}.";
        }

        Stream file;
        try
        {
            file = await store.OpenReadAsync(request.FileToken, ct);
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            return "The uploaded PDF wasn't found on the server. Import it again.";
        }

        await using (file)
        {
            var sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct));

            // Files are content-addressed, so a token whose name isn't the file's hash wasn't issued by the import.
            if (!Path.GetFileNameWithoutExtension(request.FileToken).Equals(sha256, StringComparison.Ordinal))
            {
                return "The uploaded PDF wasn't recognised. Import it again.";
            }

            var alreadyImported = await db.Documents
                .Include(d => d.Revisions)
                .FirstOrDefaultAsync(d => d.Revisions.Any(r => r.Sha256 == sha256), ct);
            if (alreadyImported is not null)
            {
                chip.Documents.Add(alreadyImported);
                return null;
            }

            file.Position = 0;
            PdfExtraction pdf;
            try
            {
                pdf = extractor.Extract(file);
            }
            catch (InvalidPdfException)
            {
                return "The uploaded file isn't a readable PDF.";
            }

            var docNumber = Trimmed(request.DocNumber);
            var document = docNumber is null
                ? null
                : await db.Documents
                    .Include(d => d.Revisions)
                    .FirstOrDefaultAsync(d => d.ManufacturerId == manufacturer.Id && d.DocNumber == docNumber, ct);

            document ??= db.Documents.Add(new Document
            {
                Manufacturer = manufacturer,
                Type = type,
                Title = Trimmed(request.Title) ?? Path.GetFileNameWithoutExtension(request.FileName),
                DocNumber = docNumber,
            }).Entity;

            var revisionLabel = Trimmed(request.Revision) ?? UnspecifiedRevision;
            if (document.Revisions.Any(r => r.Revision.Equals(revisionLabel, StringComparison.OrdinalIgnoreCase)))
            {
                return $"\"{document.Title}\" already has a revision \"{revisionLabel}\" with a different file. " +
                       "Enter this file's revision.";
            }

            var revision = new DocumentRevision
            {
                Document = document,
                Revision = revisionLabel,
                // A later revision isn't made current automatically; switching current revisions comes later.
                IsCurrent = !document.Revisions.Any(r => r.IsCurrent),
                OriginalFileName = Path.GetFileName(request.FileName),
                StoragePath = request.FileToken,
                Sha256 = sha256,
                SizeBytes = file.Length,
                PageCount = pdf.PageCount,
            };
            revision.Pages.AddRange(pdf.Pages.Select(p => new DocumentPage { PageNumber = p.PageNumber, Text = p.Text }));
            document.Revisions.Add(revision);
            chip.Documents.Add(document);
            return null;
        }
    }

    private static string? Trimmed(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
