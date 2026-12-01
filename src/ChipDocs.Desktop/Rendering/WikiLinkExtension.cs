using ChipDocs.Contracts.Notes;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;
using Markdig.Syntax.Inlines;

namespace ChipDocs.Desktop.Rendering;

/// <summary>A parsed [[target|label]] link.</summary>
public sealed class WikiLinkInline : LeafInline
{
    public required WikiLink Link { get; init; }
}

/// <summary>
/// Parses [[...]] as an inline, so links inside `code` are left alone (unlike a regex over the text).
/// Runs before Markdig's own link parser, which would otherwise treat the brackets as a link label.
/// </summary>
public sealed class WikiLinkParser : InlineParser
{
    public WikiLinkParser()
    {
        OpeningCharacters = ['['];
    }

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        if (slice.PeekChar() != '[')
        {
            return false;
        }

        var text = slice.Text;
        var innerStart = slice.Start + 2;
        var close = innerStart <= slice.End
            ? text.IndexOf("]]", innerStart, slice.End - innerStart + 1, StringComparison.Ordinal)
            : -1;
        if (close < 0 || close + 1 > slice.End)
        {
            return false;
        }

        var inner = text.Substring(innerStart, close - innerStart);
        if (inner.Contains('\n') || inner.Contains('['))
        {
            return false;
        }

        var pipe = inner.IndexOf('|');
        var link = pipe < 0 ? WikiLinks.Parse(inner, null) : WikiLinks.Parse(inner[..pipe], inner[(pipe + 1)..]);
        if (link is null)
        {
            return false;
        }

        processor.Inline = new WikiLinkInline { Link = link };
        slice.Start = close + 2;
        return true;
    }
}

public sealed class WikiLinkExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<WikiLinkParser>())
        {
            pipeline.InlineParsers.InsertBefore<LinkInlineParser>(new WikiLinkParser());
        }
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }
}
