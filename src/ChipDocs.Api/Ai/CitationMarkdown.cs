using System.Text;
using ChipDocs.Core;

namespace ChipDocs.Api.Ai;

/// <summary>
/// Turns a cited model response into note Markdown: each cited passage is followed by page links
/// such as <c>[[DS8626#p12|p.12]]</c>, which open that page in the app.
/// </summary>
public static class CitationMarkdown
{
    public static string Render(GeneratedSection section, IReadOnlyList<SourceDocument> documents)
    {
        var parts = section.Parts;
        var sb = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            var text = parts[i].Text;
            var links = Links(parts[i], documents);

            // When the next passage cites exactly the same pages on the same line, cite once, after it.
            var trimmed = text.TrimEnd();
            var trailing = text[trimmed.Length..];
            var sameAsNext = i + 1 < parts.Count && !trailing.Contains('\n') &&
                             links.Length > 0 && links == Links(parts[i + 1], documents);

            if (links.Length == 0 || sameAsNext || trimmed.Length == 0)
            {
                sb.Append(text);
            }
            else
            {
                sb.Append(trimmed).Append(' ').Append(links).Append(trailing);
            }
        }

        return sb.ToString().Trim();
    }

    private static string Links(GeneratedPart part, IReadOnlyList<SourceDocument> documents) =>
        string.Join(' ', part.Citations
            .Where(c => c.DocumentIndex >= 0 && c.DocumentIndex < documents.Count && c.StartPage > 0)
            .Select(c => (Name: LinkName(documents[c.DocumentIndex].LinkName), c.StartPage, c.EndPage))
            .Distinct()
            .Select(c => $"[[{c.Name}#p{c.StartPage}|{(c.EndPage > c.StartPage ? $"p.{c.StartPage}–{c.EndPage}" : $"p.{c.StartPage}")}]]"));

    /// <summary>Characters that would break [[name#p1|label]] syntax are dropped.</summary>
    private static string LinkName(string name)
    {
        var cleaned = new string(name.Where(c => c is not ('[' or ']' or '|' or '#' or '\n' or '\r')).ToArray()).Trim();
        return cleaned.Length == 0 ? "document" : cleaned;
    }
}
