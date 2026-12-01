using System.Text.Json;
using Anthropic.Models.Beta.Messages;
using ChipDocs.Api.Ai;
using ChipDocs.Core;

namespace ChipDocs.Tests;

/// <summary>How requests to Claude are built and how its cited answers become note Markdown. No network.</summary>
public sealed class ClaudeGeneratorTests
{
    private static readonly SectionGenerationRequest Request = new(
        "STM32F407VGT6", "STMicroelectronics", "STM32F4", "Power & supply", "Supply ranges and sequencing.",
        "Old text.",
        [
            new SourceDocument(Guid.NewGuid(), "DS8626", "STM32F405xx datasheet", new PdfContent([1, 2, 3], 203)),
            new SourceDocument(Guid.NewGuid(), "RM0090", "Reference manual",
                new PagesContent([new PageText(4, "Clock tree"), new PageText(812, "DMA2 and CCM RAM"), new PageText(813, "more")])),
        ]);

    [Fact]
    public void Answers_with_page_and_page_block_citations_become_page_links()
    {
        // A response shaped like the API's: a thinking block, then text with a PDF page citation
        // and text citing the second block (page 812) of the text-only document.
        var json = """
            {
              "id": "msg_1", "type": "message", "role": "assistant", "model": "claude-opus-5-5",
              "stop_reason": "end_turn", "stop_sequence": null,
              "usage": { "input_tokens": 1200, "output_tokens": 80, "cache_read_input_tokens": 1000, "cache_creation_input_tokens": 0 },
              "content": [
                { "type": "thinking", "thinking": "", "signature": "sig" },
                { "type": "text", "text": "VDD is 1.8 V to 3.6 V.", "citations": [
                  { "type": "page_location", "cited_text": "1.8 to 3.6 V", "document_index": 0, "document_title": "DS",
                    "start_page_number": 12, "end_page_number": 14 } ] },
                { "type": "text", "text": "\n\n- DMA2 can't reach CCM RAM.", "citations": [
                  { "type": "content_block_location", "cited_text": "CCM", "document_index": 1, "document_title": "RM",
                    "start_block_index": 1, "end_block_index": 2 } ] }
              ]
            }
            """;
        var message = BetaMessage.FromRawUnchecked(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!);

        var section = ClaudeNoteSectionGenerator.Map(message, Request);

        Assert.Equal("claude-opus-5-5", section.Model);
        Assert.Equal(new GenerationUsage(1200, 80, 1000, 0), section.Usage);
        Assert.Equal(2, section.Parts.Count);
        Assert.Equal(new PageCitation(0, 12, 13), Assert.Single(section.Parts[0].Citations));
        Assert.Equal(new PageCitation(1, 812, 812), Assert.Single(section.Parts[1].Citations));

        Assert.Equal(
            "VDD is 1.8 V to 3.6 V. [[DS8626#p12|p.12–13]]\n\n- DMA2 can't reach CCM RAM. [[RM0090#p812|p.812]]",
            CitationMarkdown.Render(section, Request.Documents));
    }

    [Fact]
    public void Refusals_are_reported_not_turned_into_text()
    {
        var json = """
            {
              "id": "msg_2", "type": "message", "role": "assistant", "model": "claude-opus-5-5",
              "stop_reason": "refusal", "stop_sequence": null,
              "stop_details": { "type": "refusal", "category": null, "explanation": "Declined." },
              "usage": { "input_tokens": 10, "output_tokens": 0 },
              "content": []
            }
            """;
        var message = BetaMessage.FromRawUnchecked(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!);

        var section = ClaudeNoteSectionGenerator.Map(message, Request);

        Assert.Empty(section.Parts);
        Assert.Equal("Declined.", section.Refusal);
    }

    [Fact]
    public void Repeated_citations_on_one_line_are_written_once()
    {
        var section = new GeneratedSection(
        [
            new GeneratedPart("Runs at 168 MHz", [new PageCitation(0, 1, 1)]),
            new GeneratedPart(" from the PLL.", [new PageCitation(0, 1, 1)]),
            new GeneratedPart("\n\nUncited line.", []),
            new GeneratedPart("\n- Pin PA9 is TX", [new PageCitation(0, 5, 5), new PageCitation(1, 4, 4)]),
        ], "m", new GenerationUsage(0, 0, 0, 0));

        Assert.Equal(
            "Runs at 168 MHz from the PLL. [[DS8626#p1|p.1]]\n\nUncited line.\n- Pin PA9 is TX [[DS8626#p5|p.5]] [[RM0090#p4|p.4]]",
            CitationMarkdown.Render(section, Request.Documents));
    }

    [Fact]
    public void Requests_send_cited_documents_cached_before_the_instruction()
    {
        var parameters = ClaudeNoteSectionGenerator.BuildParams(Request, new AiOptions());
        // The request body as it goes over the wire.
        var json = JsonSerializer.Serialize(parameters.RawBodyData);

        Assert.Equal("claude-opus-5-5", parameters.Model.Raw());
        Assert.Equal(2, CountOf(json, "\"citations\":{\"enabled\":true}"));
        Assert.Equal(1, CountOf(json, "\"cache_control\":{\"type\":\"ephemeral\"}"));
        Assert.DoesNotContain(":null", json);
        Assert.Contains("\"fallbacks\":\"default\"", json);
        Assert.Contains("\"effort\":\"high\"", json);
        Assert.Contains("[Page 812]", json);
        Assert.True(json.IndexOf("cache_control", StringComparison.Ordinal) < json.IndexOf("Old text.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_instruction_carries_the_guidance_and_any_current_text()
    {
        var instruction = ClaudeNoteSectionGenerator.Instruction(Request);

        Assert.Contains("Part: STM32F407VGT6 (STMicroelectronics, STM32F4 family)", instruction);
        Assert.Contains("What belongs in this section: Supply ranges and sequencing.", instruction);
        Assert.Contains("<current>\nOld text.\n</current>", instruction.Replace("\r\n", "\n"));
    }

    private static int CountOf(string text, string value) =>
        (text.Length - text.Replace(value, "").Length) / value.Length;
}
