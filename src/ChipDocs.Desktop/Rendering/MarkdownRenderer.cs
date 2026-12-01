using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ChipDocs.Contracts.Notes;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace ChipDocs.Desktop.Rendering;

/// <summary>How a rendered note handles its links.</summary>
public sealed record MarkdownLinkHandlers(
    Action<WikiLink> OpenWikiLink,
    Action<string> OpenUrl,
    Func<WikiLink, bool> IsResolved);

/// <summary>
/// Turns Markdown into Avalonia controls: headings, paragraphs with bold/italic/strikethrough/code,
/// lists, task lists, quotes, code blocks, tables, rules, links and [[wiki links]].
/// Colours come from theme resources via style classes (md-*) in App.axaml.
/// </summary>
public static class MarkdownRenderer
{
    public static readonly FontFamily Monospace = new("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, monospace");

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .UseTaskLists()
        .Use<WikiLinkExtension>()
        .Build();

    /// <summary>Roughly the descent of the 14 px body font.</summary>
    private const double LinkDescent = 4;

    private readonly record struct Style(bool Bold, bool Italic, bool Strike, bool Code);

    public static Control Render(string? markdown, MarkdownLinkHandlers links)
    {
        var document = Markdig.Markdown.Parse(markdown ?? "", Pipeline);
        return Blocks(document, links, spacing: 10);
    }

    private static StackPanel Blocks(IEnumerable<Block> blocks, MarkdownLinkHandlers links, double spacing)
    {
        var panel = new StackPanel { Spacing = spacing };
        foreach (var block in blocks)
        {
            if (Block(block, links) is { } control)
            {
                panel.Children.Add(control);
            }
        }

        return panel;
    }

    private static Control? Block(Block block, MarkdownLinkHandlers links) => block switch
    {
        HeadingBlock heading => Heading(heading, links),
        ParagraphBlock paragraph => Paragraph(paragraph.Inline, links),
        ListBlock list => List(list, links),
        QuoteBlock quote => Quote(quote, links),
        FencedCodeBlock or CodeBlock => CodeBox(((LeafBlock)block).Lines.ToString()),
        ThematicBreakBlock => new Border { Height = 1, Margin = new Thickness(0, 4), Classes = { "md-rule" } },
        Table table => Table(table, links),
        HtmlBlock html => CodeBox(html.Lines.ToString()),
        LeafBlock leaf when leaf.Inline is not null => Paragraph(leaf.Inline, links),
        ContainerBlock container => Blocks(container, links, spacing: 8),
        _ => null,
    };

    private static Control Heading(HeadingBlock heading, MarkdownLinkHandlers links)
    {
        var text = TextWithInlines(heading.Inline, links);
        text.FontWeight = FontWeight.SemiBold;
        text.FontSize = heading.Level switch { 1 => 20, 2 => 17, 3 => 15, _ => 14 };
        text.Margin = new Thickness(0, 4, 0, 0);
        return text;
    }

    private static Control Paragraph(ContainerInline? inline, MarkdownLinkHandlers links) => TextWithInlines(inline, links);

    private static SelectableTextBlock TextWithInlines(ContainerInline? inline, MarkdownLinkHandlers links)
    {
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "md-text" } };
        if (inline is not null)
        {
            AddInlines(text.Inlines!, inline, default, links);
        }

        return text;
    }

    private static void AddInlines(InlineCollection target, ContainerInline container, Style style, MarkdownLinkHandlers links)
    {
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    target.Add(Run(literal.Content.ToString(), style));
                    break;
                case EmphasisInline emphasis:
                    var inner = emphasis.DelimiterChar == '~'
                        ? style with { Strike = true }
                        : emphasis.DelimiterCount >= 2 ? style with { Bold = true } : style with { Italic = true };
                    AddInlines(target, emphasis, inner, links);
                    break;
                case CodeInline code:
                    target.Add(Run(code.Content, style with { Code = true }));
                    break;
                case LineBreakInline lineBreak:
                    target.Add(lineBreak.IsHard ? new LineBreak() : Run(" ", style));
                    break;
                case WikiLinkInline wiki:
                    target.Add(Link(wiki.Link.DisplayText, links.IsResolved(wiki.Link), $"[[{wiki.Link.Target}]]",
                        () => links.OpenWikiLink(wiki.Link)));
                    break;
                case LinkInline { IsImage: true } image:
                    target.Add(Run($"[image: {PlainText(image)}]", style with { Italic = true }));
                    break;
                case LinkInline link:
                    var url = link.Url ?? "";
                    var label = PlainText(link);
                    target.Add(Link(label.Length > 0 ? label : url, true, url, () => links.OpenUrl(url)));
                    break;
                case AutolinkInline autolink:
                    target.Add(Link(autolink.Url, true, autolink.Url, () => links.OpenUrl(autolink.Url)));
                    break;
                case HtmlEntityInline entity:
                    target.Add(Run(entity.Transcoded.ToString(), style));
                    break;
                case HtmlInline html:
                    target.Add(Run(html.Tag, style with { Code = true }));
                    break;
                case TaskList task:
                    target.Add(Run(task.Checked ? "☑ " : "☐ ", style));
                    break;
                case ContainerInline nested:
                    AddInlines(target, nested, style, links);
                    break;
                default:
                    target.Add(Run(inline.ToString() ?? "", style));
                    break;
            }
        }
    }

    private static Run Run(string text, Style style)
    {
        var run = new Run(text);
        if (style.Bold)
            run.FontWeight = FontWeight.SemiBold;
        if (style.Italic)
            run.FontStyle = FontStyle.Italic;
        if (style.Strike)
            run.TextDecorations = TextDecorations.Strikethrough;
        if (style.Code)
        {
            run.FontFamily = Monospace;
            run.Background = ThemeBrush("CodeBackground");
        }

        return run;
    }

    private static InlineUIContainer Link(string text, bool resolved, string tooltip, Action open)
    {
        var label = new TextBlock
        {
            Text = text,
            Cursor = new Cursor(StandardCursorType.Hand),
            Classes = { resolved ? "md-link" : "md-link-missing" },
            // The container sits on the text baseline; pulling it down by the font's descent puts the
            // link's own baseline there, so it lines up with the surrounding words.
            Margin = new Thickness(0, 0, 0, -LinkDescent),
        };
        ToolTip.SetTip(label, resolved ? tooltip : $"{tooltip} isn't in the library");

        // React on press and mark it handled: the surrounding SelectableTextBlock would otherwise
        // capture the pointer to start a selection, and the link would never see a tap.
        label.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(label).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                open();
            }
        };
        return new InlineUIContainer(label) { BaselineAlignment = BaselineAlignment.Baseline };
    }

    private static Control List(ListBlock list, MarkdownLinkHandlers links)
    {
        var panel = new StackPanel { Spacing = 4 };
        var number = list.IsOrdered && int.TryParse(list.OrderedStart, out var start) ? start : 1;
        foreach (var item in list.OfType<ListItemBlock>())
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var marker = new TextBlock
            {
                Text = list.IsOrdered ? $"{number++}." : "•",
                MinWidth = 18,
                Margin = new Thickness(4, 0, 6, 0),
                Classes = { "md-text" },
            };
            var content = Blocks(item, links, spacing: 4);
            Grid.SetColumn(content, 1);
            row.Children.Add(marker);
            row.Children.Add(content);
            panel.Children.Add(row);
        }

        return panel;
    }

    private static Control Quote(QuoteBlock quote, MarkdownLinkHandlers links) => new Border
    {
        Classes = { "md-quote" },
        BorderThickness = new Thickness(3, 0, 0, 0),
        Padding = new Thickness(12, 2, 0, 2),
        Child = Blocks(quote, links, spacing: 8),
    };

    private static Control CodeBox(string code) => new Border
    {
        Classes = { "md-code" },
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(12, 10),
        Child = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new SelectableTextBlock { Text = code.TrimEnd('\n'), FontFamily = Monospace, FontSize = 13 },
        },
    };

    private static Control Table(Table table, MarkdownLinkHandlers links)
    {
        var rows = table.OfType<TableRow>().ToList();
        var columns = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
        var grid = new Grid();
        for (var c = 0; c < columns; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (var r = 0; r < rows.Count; r++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var r = 0; r < rows.Count; r++)
        {
            var cells = rows[r].OfType<TableCell>().ToList();
            for (var c = 0; c < columns; c++)
            {
                var content = c < cells.Count ? Blocks(cells[c], links, spacing: 4) : new StackPanel();
                if (rows[r].IsHeader)
                {
                    foreach (var text in content.Children.OfType<TextBlock>())
                        text.FontWeight = FontWeight.SemiBold;
                }

                var cell = new Border
                {
                    Classes = { rows[r].IsHeader ? "md-cell-header" : "md-cell" },
                    BorderThickness = new Thickness(c == 0 ? 1 : 0, r == 0 ? 1 : 0, 1, 1),
                    Padding = new Thickness(10, 6),
                    Child = content,
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    private static string PlainText(ContainerInline container) =>
        string.Concat(container.Descendants<LiteralInline>().Select(l => l.Content.ToString()));

    private static IBrush? ThemeBrush(string key)
    {
        var app = Application.Current;
        return app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value as IBrush : null;
    }
}
