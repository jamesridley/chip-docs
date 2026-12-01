using ChipDocs.Contracts.Notes;

namespace ChipDocs.Tests;

/// <summary>The template Markdown format and [[link]] syntax. No Docker needed.</summary>
public sealed class NoteFormatTests
{
    [Fact]
    public void Template_markdown_parses_name_description_sections_and_keys()
    {
        var parsed = NoteTemplateMarkdown.Parse("""
            # Microcontroller
            For MCUs.

            ## Power & supply {#power}
            Supply ranges and sequencing.

            ## Clocks
            Oscillators and PLL limits.
            More guidance.
            """, out var errors);

        Assert.Empty(errors);
        Assert.NotNull(parsed);
        Assert.Equal("Microcontroller", parsed.Name);
        Assert.Equal("For MCUs.", parsed.Description);
        Assert.Collection(parsed.Sections,
            s => Assert.Equal(("power", "Power & supply", "Supply ranges and sequencing."), (s.Key, s.Heading, s.Guidance)),
            s => Assert.Equal(("clocks", "Clocks", "Oscillators and PLL limits.\nMore guidance."), (s.Key, s.Heading, s.Guidance)));
    }

    [Fact]
    public void Formatting_writes_keys_out_so_renaming_a_heading_keeps_its_key()
    {
        var first = NoteTemplateMarkdown.Parse("# T\n## Gotchas & traps\nx", out _)!;
        var formatted = NoteTemplateMarkdown.Format(first.Name, first.Description, first.Sections);
        Assert.Contains("## Gotchas & traps {#gotchas-traps}", formatted);

        var renamed = NoteTemplateMarkdown.Parse(formatted.Replace("Gotchas & traps", "Pitfalls"), out var errors)!;

        Assert.Empty(errors);
        Assert.Equal(("gotchas-traps", "Pitfalls"), (renamed.Sections[0].Key, renamed.Sections[0].Heading));
    }

    [Fact]
    public void Generated_keys_never_collide()
    {
        var parsed = NoteTemplateMarkdown.Parse("# T\n## Notes\n## Notes\n## Other {#notes-2}", out var errors)!;

        Assert.Empty(errors);
        Assert.Equal(["notes", "notes-3", "notes-2"], parsed.Sections.Select(s => s.Key));
    }

    [Theory]
    [InlineData("## Only a section", "name")]
    [InlineData("# Name only", "at least one section")]
    [InlineData("# T\n## A {#same}\n## B {#same}", "used twice")]
    [InlineData("# T\n## A {#Bad Key}", "isn't a valid key")]
    [InlineData("# T\n# Second\n## A", "only one")]
    public void Template_mistakes_are_explained(string markdown, string expected)
    {
        var parsed = NoteTemplateMarkdown.Parse(markdown, out var errors);

        Assert.Null(parsed);
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Links_are_found_with_labels_and_pages()
    {
        var links = WikiLinks.Find(
            "See [[STM32F407VGT6]], [[RM0090#p812|DMA limits]], [[DS8626 #page=12]] and [[Rd-03D Manual#p 3]].").ToList();

        Assert.Equal(4, links.Count);
        Assert.Equal(("STM32F407VGT6", null, null), (links[0].Name, links[0].Label, links[0].Page));
        Assert.Equal(("RM0090", "DMA limits", 812), (links[1].Name, links[1].Label, links[1].Page));
        Assert.Equal(("DS8626", 12), (links[2].Name, links[2].Page));
        Assert.Equal(("Rd-03D Manual", 3), (links[3].Name, links[3].Page));
        Assert.Equal("RM0090 p.812", links[1] with { Label = null } is var l ? l.DisplayText : "");
    }

    [Theory]
    [InlineData("[[]]")]
    [InlineData("[[ ]]")]
    [InlineData("[[#p12]]")]
    [InlineData("[single] brackets")]
    public void Empty_or_partial_links_are_ignored(string text) => Assert.Empty(WikiLinks.Find(text));
}
