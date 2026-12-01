using System.Text.RegularExpressions;

namespace ChipDocs.Contracts.Notes;

/// <summary>
/// A link written as <c>[[target]]</c> or <c>[[target|label]]</c>:
/// <list type="bullet">
/// <item><c>[[STM32F407VGT6]]</c> links to a chip by part number.</item>
/// <item><c>[[RM0090#p812]]</c> links to page 812 of a document, named by its doc number or title.</item>
/// </list>
/// </summary>
/// <param name="Target">Everything before the <c>|</c>, as written.</param>
/// <param name="Name">The target without the page part.</param>
/// <param name="Page">The page number, if the target has <c>#p…</c>.</param>
public sealed record WikiLink(string Target, string? Label, string Name, int? Page)
{
    public string DisplayText => Label ?? (Page is { } p ? $"{Name} p.{p}" : Name);
}

public static partial class WikiLinks
{
    public const int MaxTargetLength = 300;

    /// <summary>Every [[link]] in the text (including any inside code; callers that render Markdown skip those).</summary>
    public static IEnumerable<WikiLink> Find(string markdown)
    {
        foreach (Match m in Pattern().Matches(markdown ?? ""))
        {
            if (Parse(m.Groups["target"].Value, m.Groups["label"].Success ? m.Groups["label"].Value : null) is { } link)
            {
                yield return link;
            }
        }
    }

    /// <summary>Parses the inside of a [[...]] link, e.g. "RM0090#p812|DMA limits".</summary>
    public static WikiLink? Parse(string target, string? label)
    {
        target = target.Trim();
        label = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        if (target.Length is 0 or > MaxTargetLength)
        {
            return null;
        }

        var page = PagePart().Match(target);
        if (page.Success && int.TryParse(page.Groups["page"].Value, out var pageNumber) && pageNumber > 0)
        {
            var name = target[..page.Index].Trim();
            return name.Length == 0 ? null : new WikiLink(target, label, name, pageNumber);
        }

        return new WikiLink(target, label, target, null);
    }

    [GeneratedRegex(@"\[\[(?<target>[^\[\]\|\n]+?)(?:\|(?<label>[^\[\]\n]+?))?\]\]")]
    private static partial Regex Pattern();

    /// <summary>"#p812", "#page812", "#page=812", "#page 812".</summary>
    [GeneratedRegex(@"#\s*p(?:age)?\s*=?\s*(?<page>\d{1,6})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex PagePart();
}
