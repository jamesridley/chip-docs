using System.Text;
using ChipDocs.Core;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace ChipDocs.Api.Documents;

/// <summary>Text pulled out of a PDF, page by page.</summary>
/// <param name="InfoTitle">The Title field from the PDF's properties, often empty or a file name.</param>
/// <param name="FirstPageHeading">The largest text on page 1, usually the document title.</param>
public sealed record PdfExtraction(
    int PageCount,
    string? InfoTitle,
    string? FirstPageHeading,
    IReadOnlyList<PageText> Pages);

public sealed class InvalidPdfException(string message, Exception inner) : Exception(message, inner);

public sealed class PdfTextExtractor
{
    public PdfExtraction Extract(Stream pdf)
    {
        try
        {
            using var document = PdfDocument.Open(pdf);
            var pages = new List<PageText>(document.NumberOfPages);
            string? heading = null;

            foreach (var page in document.GetPages())
            {
                pages.Add(new PageText(page.Number, Clean(ContentOrderTextExtractor.GetText(page))));
                if (page.Number == 1)
                {
                    heading = LargestText(page);
                }
            }

            return new PdfExtraction(document.NumberOfPages, NullIfBlank(document.Information.Title), heading, pages);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidPdfException("The file isn't a readable PDF.", ex);
        }
    }

    /// <summary>Joins the words set in the biggest font on the page, e.g. a cover-page title.</summary>
    private static string? LargestText(Page page)
    {
        // Gap-based word splitting: many PDFs position words without actual space characters.
        var words = page.GetWords(NearestNeighbourWordExtractor.Instance)
            .Where(w => w.Letters.Count > 0 && !string.IsNullOrWhiteSpace(w.Text))
            .Select(w => (w.Text, Size: w.Letters.Average(l => l.PointSize)))
            .ToList();
        if (words.Count == 0)
        {
            return null;
        }

        var largest = words.Max(w => w.Size);
        var text = string.Join(' ', words.Where(w => w.Size >= largest * 0.9).Select(w => w.Text));
        return NullIfBlank(Clean(text));
    }

    /// <summary>Postgres text can't hold NUL, and PDFs often contain stray control characters.</summary>
    private static string Clean(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Replace("\r\n", "\n"))
        {
            if (c == '\n' || c == '\t' || !char.IsControl(c))
            {
                sb.Append(c);
            }
            else if (c == '\r')
            {
                sb.Append('\n');
            }
        }

        return sb.ToString().Replace("\n\n\n", "\n\n");
    }

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
