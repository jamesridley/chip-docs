using Anthropic;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using ChipDocs.Core;
using Microsoft.Extensions.Options;

namespace ChipDocs.Api.Ai;

/// <summary>
/// Drafts a note section with Claude. The chip's documents go first (with citations on), then the
/// section's instruction, so drafting several sections of one chip reuses the cached documents.
/// </summary>
public sealed class ClaudeNoteSectionGenerator(AnthropicClient client, IOptions<AiOptions> options) : INoteSectionGenerator
{
    internal const string SystemPrompt = """
        You write sections of engineering notes about electronic parts (chips and modules) for a hardware and firmware team.

        Work only from the attached documents. Every factual statement (values, limits, pin and register names, timing, behaviour) must come from them; your citations are checked. If the documents don't cover something the section asks for, say in one line that the attached documents don't cover it. Don't guess and don't use outside knowledge.

        Write Markdown that suits a note: short paragraphs, bullet lists for facts, and a table when listing several values. Don't repeat the section heading and don't add a title, preamble or closing summary. Be concise: give the facts an engineer needs while designing or debugging, not a general description. Use the documents' exact names for pins, registers and parameters, with units.

        Don't write links or page references yourself; your citations are turned into page links automatically.
        """;

    public async Task<GeneratedSection> GenerateAsync(SectionGenerationRequest request, CancellationToken ct = default)
    {
        var response = await client.Beta.Messages.Create(BuildParams(request, options.Value), ct);
        return Map(response, request);
    }

    internal static MessageCreateParams BuildParams(SectionGenerationRequest request, AiOptions o)
    {
        var content = new List<BetaContentBlockParam>();
        for (var i = 0; i < request.Documents.Count; i++)
        {
            var document = request.Documents[i];
            // Optional fields are only set when used: assigning null would send an explicit null.
            var block = new BetaRequestDocumentBlock
            {
                Source = Source(document.Content),
                Title = document.Title,
                Citations = new BetaCitationsConfigParam { Enabled = true },
            };
            if (document.Content is PagesContent pages)
            {
                block = block with
                {
                    Context = "Only these pages of a longer document were included: " +
                              $"{string.Join(", ", pages.Pages.Select(p => p.PageNumber))}. Each block starts with its page number.",
                };
            }

            if (i == request.Documents.Count - 1)
            {
                // Cache everything up to the last document: the instruction after it changes per section.
                block = block with { CacheControl = new BetaCacheControlEphemeral() };
            }

            content.Add(block);
        }

        content.Add(new BetaTextBlockParam { Text = Instruction(request) });

        return new MessageCreateParams
        {
            Model = o.Model,
            MaxTokens = o.MaxOutputTokens,
            // If a safety classifier declines, the server re-serves the request on a fallback model.
            Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
            Fallbacks = new Default(),
            OutputConfig = new BetaOutputConfig { Effort = ParseEffort(o.Effort) },
            System = new List<BetaTextBlockParam> { new() { Text = SystemPrompt } },
            Messages = [new BetaUserMessageParam { Content = content }],
        };
    }

    internal static string Instruction(SectionGenerationRequest r)
    {
        var current = string.IsNullOrWhiteSpace(r.CurrentText)
            ? ""
            : $"""

               The section currently reads:
               <current>
               {r.CurrentText.Trim()}
               </current>
               Write an improved replacement: keep what the documents support, correct anything they contradict, and add what's missing.

               """;

        return $"""
            Part: {r.PartNumber} ({r.Manufacturer}, {r.Family} family)
            Section: {r.Heading}
            What belongs in this section: {r.Guidance ?? "Whatever the heading asks for."}
            {current}
            Write the body of the "{r.Heading}" section now. Markdown only, no heading. Usually under 250 words.
            """;
    }

    internal static GeneratedSection Map(BetaMessage response, SectionGenerationRequest request)
    {
        var usage = new GenerationUsage(
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            response.Usage.CacheReadInputTokens ?? 0,
            response.Usage.CacheCreationInputTokens ?? 0);
        // With refusal fallbacks the answering model can differ from the one requested.
        var model = response.Model.Raw();

        if (response.StopReason == "refusal")
        {
            var reason = response.StopDetails?.Explanation;
            return new GeneratedSection([], model, usage,
                string.IsNullOrWhiteSpace(reason) ? "The model declined to write this section." : reason);
        }

        var parts = new List<GeneratedPart>();
        foreach (var block in response.Content)
        {
            if (!block.TryPickText(out var text))
                continue; // thinking blocks etc.

            var citations = new List<PageCitation>();
            foreach (var citation in text.Citations ?? [])
            {
                if (citation.TryPickCitationPageLocation(out var page))
                {
                    // end_page_number is exclusive.
                    var start = (int)page.StartPageNumber;
                    citations.Add(new PageCitation((int)page.DocumentIndex, start, Math.Max(start, (int)page.EndPageNumber - 1)));
                }
                else if (citation.TryPickCitationContentBlockLocation(out var blocks) &&
                         PageOfBlock(request, (int)blocks.DocumentIndex, (int)blocks.StartBlockIndex) is { } startPage)
                {
                    // Text documents have one block per page; end_block_index is exclusive.
                    var endPage = PageOfBlock(request, (int)blocks.DocumentIndex, (int)blocks.EndBlockIndex - 1) ?? startPage;
                    citations.Add(new PageCitation((int)blocks.DocumentIndex, startPage, Math.Max(startPage, endPage)));
                }
            }

            parts.Add(new GeneratedPart(text.Text, citations));
        }

        return new GeneratedSection(parts, model, usage);
    }

    private static int? PageOfBlock(SectionGenerationRequest request, int documentIndex, int blockIndex) =>
        documentIndex >= 0 && documentIndex < request.Documents.Count &&
        request.Documents[documentIndex].Content is PagesContent pages &&
        blockIndex >= 0 && blockIndex < pages.Pages.Count
            ? pages.Pages[blockIndex].PageNumber
            : null;

    private static BetaRequestDocumentBlockSource Source(SourceContent content) => content switch
    {
        PdfContent pdf => new BetaBase64PdfSource { Data = Convert.ToBase64String(pdf.Bytes) },
        PagesContent pages => new BetaContentBlockSource
        {
            Content = pages.Pages
                .Select(p => (MessageBetaContentBlockSourceContent)new BetaTextBlockParam { Text = $"[Page {p.PageNumber}]\n{p.Text}" })
                .ToList(),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(content)),
    };

    private static Effort ParseEffort(string effort) => effort.Trim().ToLowerInvariant() switch
    {
        "low" => Effort.Low,
        "medium" => Effort.Medium,
        "max" => Effort.Max,
        _ => Effort.High,
    };
}
