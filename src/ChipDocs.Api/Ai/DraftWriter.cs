using System.Text.RegularExpressions;
using Anthropic.Exceptions;
using ChipDocs.Core;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NpgsqlTypes;

namespace ChipDocs.Api.Ai;

/// <summary>Writes one draft: gathers the chip's documents, asks the model, stores the cited Markdown.</summary>
public sealed partial class DraftWriter(
    ChipDocsDbContext db,
    IFileStore files,
    IServiceProvider services,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<DraftWriter> logger)
{
    public async Task RunAsync(Guid draftId, CancellationToken ct)
    {
        var draft = await db.NoteSectionDrafts.SingleOrDefaultAsync(d => d.Id == draftId, ct);
        if (draft is not { Status: DraftStatus.Queued })
            return; // Discarded, or already handled.

        draft.Status = DraftStatus.Running;
        await db.SaveChangesAsync(ct);

        try
        {
            var generator = services.GetService<INoteSectionGenerator>()
                            ?? throw new DraftInputException("AI drafting isn't set up on the server.");
            var request = await BuildRequestAsync(draft, ct);
            draft.Sources = Describe(request.Documents);

            var result = await generator.GenerateAsync(request, ct);
            draft.Model = result.Model;
            draft.InputTokens = result.Usage.InputTokens;
            draft.OutputTokens = result.Usage.OutputTokens;
            draft.CacheReadTokens = result.Usage.CacheReadTokens;
            draft.CacheWriteTokens = result.Usage.CacheWriteTokens;
            logger.LogInformation(
                "Drafted {Section} for chip {Chip} with {Model}: {Input} input ({CacheRead} cached, {CacheWrite} cache-written), {Output} output tokens",
                draft.SectionKey, draft.ChipId, result.Model, result.Usage.InputTokens, result.Usage.CacheReadTokens,
                result.Usage.CacheWriteTokens, result.Usage.OutputTokens);

            if (result.Refusal is { } refusal)
            {
                Fail(draft, $"Claude declined to write this section: {refusal}");
            }
            else
            {
                var markdown = CitationMarkdown.Render(result, request.Documents);
                if (string.IsNullOrWhiteSpace(markdown))
                {
                    Fail(draft, "Claude returned an empty draft. Try again.");
                }
                else
                {
                    draft.Markdown = markdown;
                    draft.Status = DraftStatus.Ready;
                    draft.Error = null;
                }
            }
        }
        catch (DraftInputException ex)
        {
            Fail(draft, ex.Message);
        }
        catch (AnthropicRateLimitException)
        {
            Fail(draft, "Claude is busy right now (rate limited). Try again in a minute.");
        }
        catch (AnthropicUnauthorizedException)
        {
            Fail(draft, "The server's Anthropic API key was rejected. Check Ai:ApiKey or ANTHROPIC_API_KEY on the API server.");
        }
        catch (Anthropic5xxException)
        {
            Fail(draft, "The Claude API had a server error. Try again.");
        }
        catch (AnthropicIOException)
        {
            Fail(draft, "The API server couldn't reach the Claude API.");
        }
        catch (AnthropicApiException ex)
        {
            logger.LogWarning(ex, "Claude rejected the draft request for {Section} on {Chip}", draft.SectionKey, draft.ChipId);
            Fail(draft, $"Claude rejected the request: {ex.Message}");
        }

        draft.CompletedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Discarded while it was being written; nothing to keep.
        }
    }

    private static void Fail(NoteSectionDraft draft, string message)
    {
        draft.Status = DraftStatus.Failed;
        draft.Error = message;
        draft.Markdown = null;
    }

    private async Task<SectionGenerationRequest> BuildRequestAsync(NoteSectionDraft draft, CancellationToken ct)
    {
        var chip = await db.Chips.AsNoTracking()
            .Where(c => c.Id == draft.ChipId)
            .Select(c => new { c.PartNumber, Family = c.Family.Name, Manufacturer = c.Family.Manufacturer.Name, c.NoteTemplateId })
            .SingleAsync(ct);

        var templateSection = await db.NoteTemplateSections.AsNoTracking()
            .Where(s => s.Key == draft.SectionKey &&
                        (chip.NoteTemplateId != null ? s.TemplateId == chip.NoteTemplateId : s.Template.IsDefault))
            .Select(s => new { s.Heading, s.Guidance })
            .SingleOrDefaultAsync(ct);
        var saved = await db.ChipNoteSections.AsNoTracking()
            .Where(s => s.ChipId == draft.ChipId && s.SectionKey == draft.SectionKey)
            .Select(s => new { s.Heading, s.BodyMarkdown })
            .SingleOrDefaultAsync(ct);

        var heading = templateSection?.Heading ?? saved?.Heading ?? draft.SectionKey;
        var guidance = templateSection?.Guidance;
        var documents = await SourcesAsync(draft.ChipId, $"{heading} {guidance}", ct);

        return new SectionGenerationRequest(
            chip.PartNumber, chip.Manufacturer, chip.Family, heading, guidance,
            string.IsNullOrWhiteSpace(saved?.BodyMarkdown) ? null : saved.BodyMarkdown,
            documents);
    }

    /// <summary>
    /// Datasheets first, then other documents. Each goes in whole as a PDF while the page and size budgets
    /// allow; after that, only the pages that best match the section are sent, as text.
    /// </summary>
    private async Task<List<SourceDocument>> SourcesAsync(Guid chipId, string sectionQuery, CancellationToken ct)
    {
        var o = options.Value;
        var documents = await db.Chips.AsNoTracking()
            .Where(c => c.Id == chipId)
            .SelectMany(c => c.Documents)
            .Select(d => new
            {
                d.Title,
                d.DocNumber,
                d.Type,
                Revision = d.Revisions
                    .OrderByDescending(r => r.IsCurrent).ThenByDescending(r => r.CreatedAt)
                    .Select(r => new { r.Id, r.StoragePath, r.PageCount, r.SizeBytes })
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        var sources = new List<SourceDocument>();
        var pdfPages = 0;
        var pdfBytes = 0L;
        foreach (var d in documents.Where(d => d.Revision is not null).OrderBy(d => TypeOrder(d.Type)).ThenBy(d => d.Title))
        {
            var revision = d.Revision!;
            var linkName = string.IsNullOrWhiteSpace(d.DocNumber) ? d.Title : d.DocNumber;

            if (pdfPages + revision.PageCount <= o.MaxPdfPages && pdfBytes + revision.SizeBytes <= o.MaxPdfBytes)
            {
                try
                {
                    await using var stream = await files.OpenReadAsync(revision.StoragePath, ct);
                    using var buffer = new MemoryStream();
                    await stream.CopyToAsync(buffer, ct);
                    sources.Add(new SourceDocument(revision.Id, linkName, d.Title, new PdfContent(buffer.ToArray(), revision.PageCount)));
                    pdfPages += revision.PageCount;
                    pdfBytes += revision.SizeBytes;
                    continue;
                }
                catch (FileNotFoundException)
                {
                    logger.LogWarning("The PDF for {Document} is missing from the file store; using its stored text", d.Title);
                }
            }

            var pages = await RelevantPagesAsync(revision.Id, sectionQuery, o.MaxTextPagesPerDocument, ct);
            if (pages.Count > 0)
            {
                sources.Add(new SourceDocument(revision.Id, linkName, d.Title, new PagesContent(pages)));
            }
        }

        return sources.Count > 0
            ? sources
            : throw new DraftInputException("This chip has no documents to draft from. Attach a datasheet first.");
    }

    /// <summary>The pages that best match the section's heading and guidance, in page order. Page 1 is always included.</summary>
    private async Task<List<PageText>> RelevantPagesAsync(Guid revisionId, string sectionQuery, int limit, CancellationToken ct)
    {
        var terms = Words().Matches(sectionQuery).Select(m => m.Value.ToLowerInvariant()).Distinct().Take(25).ToList();
        var pages = db.DocumentPages.AsNoTracking().Where(p => p.DocumentRevisionId == revisionId);

        List<PageText> best = [];
        if (terms.Count > 0)
        {
            var query = string.Join(" | ", terms);
            best = await pages
                .Where(p => EF.Property<NpgsqlTsVector>(p, ChipDocsDbContext.PageSearchVector)
                    .Matches(EF.Functions.ToTsQuery("english", query)))
                .OrderByDescending(p => EF.Property<NpgsqlTsVector>(p, ChipDocsDbContext.PageSearchVector)
                    .Rank(EF.Functions.ToTsQuery("english", query)))
                .Take(limit)
                .Select(p => new PageText(p.PageNumber, p.Text))
                .ToListAsync(ct);
        }

        if (best.Count == 0)
        {
            best = await pages.OrderBy(p => p.PageNumber).Take(limit)
                .Select(p => new PageText(p.PageNumber, p.Text)).ToListAsync(ct);
        }
        else if (best.All(p => p.PageNumber != 1) &&
                 await pages.Where(p => p.PageNumber == 1).Select(p => new PageText(p.PageNumber, p.Text)).FirstOrDefaultAsync(ct) is { } first)
        {
            best.Add(first);
        }

        return best.OrderBy(p => p.PageNumber).ToList();
    }

    private static string Describe(IReadOnlyList<SourceDocument> documents) => string.Join("; ", documents.Select(d => d.Content switch
    {
        PdfContent pdf => $"{d.LinkName} (whole PDF, {pdf.PageCount} pages)",
        PagesContent pages => $"{d.LinkName} ({pages.Pages.Count} most relevant pages)",
        _ => d.LinkName,
    }));

    private static int TypeOrder(DocumentType type) => type switch
    {
        DocumentType.Datasheet => 0,
        DocumentType.Errata => 1,
        DocumentType.ReferenceManual => 2,
        DocumentType.UserGuide => 3,
        _ => 4,
    };

    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9]{2,}")]
    private static partial Regex Words();
}

/// <summary>A problem with what we'd send to the model, written for the user.</summary>
public sealed class DraftInputException(string message) : Exception(message);
