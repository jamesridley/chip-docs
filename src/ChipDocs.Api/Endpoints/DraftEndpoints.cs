using ChipDocs.Api.Ai;
using ChipDocs.Contracts.Notes;
using ChipDocs.Core;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ChipDocs.Api.Endpoints;

/// <summary>
/// AI drafts of note sections. A draft is queued, written in the background from the chip's documents,
/// and only becomes note text when someone accepts it (or edits and saves it).
/// </summary>
public static class DraftEndpoints
{
    public static IEndpointRouteBuilder MapDraftEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ai/status", GetStatus).WithTags("AI drafts");

        var group = app.MapGroup("/api/chips/{id:guid}/note").WithTags("AI drafts");
        group.MapPost("/sections/{key}/draft", DraftSection);
        group.MapPost("/draft", DraftEmptySections);
        group.MapPost("/sections/{key}/draft/accept", AcceptDraft);
        group.MapDelete("/sections/{key}/draft", DiscardDraft);
        return app;
    }

    private static Ok<AiStatus> GetStatus(IServiceProvider services, IOptions<AiOptions> options) =>
        TypedResults.Ok(NoteEndpoints.AiEnabled(services)
            ? new AiStatus(true, options.Value.Model, $"Drafts are written by {options.Value.Model}.")
            : new AiStatus(false, null,
                "AI drafting isn't set up on the server. Set Ai:ApiKey (user secrets) or ANTHROPIC_API_KEY for the API."));

    /// <summary>Queues a draft of one section. If the section has text, the draft is a suggested replacement.</summary>
    private static async Task<Results<Accepted<NoteDraftItem>, NotFound, ValidationProblem, Conflict<string>, ProblemHttpResult>> DraftSection(
        Guid id, string key, ChipDocsDbContext db, DraftQueue queue, IServiceProvider services, CancellationToken ct)
    {
        if (await CheckCanDraftAsync(id, db, services, ct) is { } problem)
            return problem;

        if (!NoteTemplateMarkdown.IsValidKey(key) || !await SectionExistsAsync(db, id, key, ct))
            return TypedResults.NotFound();

        var draft = await db.NoteSectionDrafts.SingleOrDefaultAsync(d => d.ChipId == id && d.SectionKey == key, ct);
        if (draft is { Status: DraftStatus.Queued or DraftStatus.Running })
            return TypedResults.Conflict("This section is already being drafted.");

        draft = Requeue(db, draft, id, key);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return TypedResults.Conflict("This section is already being drafted.");
        }

        await queue.EnqueueAsync(draft.Id, ct);
        return TypedResults.Accepted($"/api/chips/{id}/note", NoteEndpoints.ToDraftItem(draft));
    }

    /// <summary>Queues drafts for every template section that's empty and has no draft yet.</summary>
    private static async Task<Results<Accepted<DraftNoteResult>, NotFound, ProblemHttpResult>> DraftEmptySections(
        Guid id, ChipDocsDbContext db, DraftQueue queue, IServiceProvider services, CancellationToken ct)
    {
        var chip = await db.Chips.AsNoTracking().Where(c => c.Id == id).Select(c => new { c.NoteTemplateId }).SingleOrDefaultAsync(ct);
        if (chip is null)
            return TypedResults.NotFound();

        if (await CheckCanDraftAsync(id, db, services, ct) is { } problem)
            return problem;

        var keys = await db.NoteTemplateSections.AsNoTracking()
            .Where(s => chip.NoteTemplateId != null ? s.TemplateId == chip.NoteTemplateId : s.Template.IsDefault)
            .OrderBy(s => s.SortOrder)
            .Select(s => s.Key)
            .ToListAsync(ct);
        var written = await db.ChipNoteSections.AsNoTracking()
            .Where(s => s.ChipId == id && s.BodyMarkdown != "")
            .Select(s => s.SectionKey)
            .ToListAsync(ct);
        var drafts = await db.NoteSectionDrafts.Where(d => d.ChipId == id).ToListAsync(ct);

        var queued = new List<NoteSectionDraft>();
        foreach (var key in keys.Except(written))
        {
            var existing = drafts.FirstOrDefault(d => d.SectionKey == key);
            if (existing is { Status: not DraftStatus.Failed })
                continue; // Already drafted or on its way; leave it for review.
            queued.Add(Requeue(db, existing, id, key));
        }

        await db.SaveChangesAsync(ct);
        foreach (var draft in queued)
            await queue.EnqueueAsync(draft.Id, ct);

        var message = queued.Count switch
        {
            0 => "Every section already has text or a draft.",
            1 => "Drafting 1 section.",
            _ => $"Drafting {queued.Count} sections.",
        };
        return TypedResults.Accepted($"/api/chips/{id}/note", new DraftNoteResult(queued.Select(d => d.SectionKey).ToList(), message));
    }

    /// <summary>Makes a ready draft the section's text, marked as AI-written and reviewed.</summary>
    private static async Task<Results<Ok<ChipNoteSectionItem>, NotFound, Conflict<ChipNoteSectionItem>>> AcceptDraft(
        Guid id, string key, AcceptDraftRequest request, ChipDocsDbContext db, ICurrentUser user, TimeProvider clock,
        CancellationToken ct)
    {
        var draft = await db.NoteSectionDrafts.SingleOrDefaultAsync(
            d => d.ChipId == id && d.SectionKey == key && d.Status == DraftStatus.Ready, ct);
        var chip = await db.Chips.AsNoTracking().Where(c => c.Id == id).Select(c => new { c.NoteTemplateId }).SingleOrDefaultAsync(ct);
        if (draft is null || chip is null)
            return TypedResults.NotFound();

        var templateSection = await NoteEndpoints.TemplateSectionAsync(db, chip.NoteTemplateId, key, ct);
        var section = await db.ChipNoteSections.SingleOrDefaultAsync(s => s.ChipId == id && s.SectionKey == key, ct);
        if (section is null)
        {
            section = new ChipNoteSection { ChipId = id, SectionKey = key, Heading = templateSection?.Heading ?? key };
            db.ChipNoteSections.Add(section);
        }
        else
        {
            // The draft replaces the text the reviewer saw; if someone changed it since, let them look again.
            if (request.Version != section.Version)
                return TypedResults.Conflict(NoteEndpoints.ToItem(key, templateSection, section, draft));
            db.Entry(section).Property(s => s.Version).OriginalValue = request.Version!.Value;
        }

        section.BodyMarkdown = draft.Markdown ?? "";
        section.Heading = templateSection?.Heading ?? section.Heading;
        section.Source = NoteSource.Ai;
        section.Model = draft.Model;
        section.ReviewedAt = clock.GetUtcNow();
        section.ReviewedBy = user.UserId;
        db.NoteSectionDrafts.Remove(draft);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException ||
                                   ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            var current = await db.ChipNoteSections.AsNoTracking().SingleOrDefaultAsync(s => s.ChipId == id && s.SectionKey == key, ct);
            var currentDraft = await db.NoteSectionDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.ChipId == id && d.SectionKey == key, ct);
            return TypedResults.Conflict(NoteEndpoints.ToItem(key, templateSection, current, currentDraft));
        }

        return TypedResults.Ok(NoteEndpoints.ToItem(key, templateSection, section));
    }

    private static async Task<Results<NoContent, NotFound>> DiscardDraft(Guid id, string key, ChipDocsDbContext db, CancellationToken ct)
    {
        var deleted = await db.NoteSectionDrafts.Where(d => d.ChipId == id && d.SectionKey == key).ExecuteDeleteAsync(ct);
        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    private static NoteSectionDraft Requeue(ChipDocsDbContext db, NoteSectionDraft? draft, Guid chipId, string key)
    {
        if (draft is null)
        {
            draft = new NoteSectionDraft { ChipId = chipId, SectionKey = key };
            db.NoteSectionDrafts.Add(draft);
            return draft;
        }

        draft.Status = DraftStatus.Queued;
        draft.Markdown = null;
        draft.Model = null;
        draft.Error = null;
        draft.Sources = null;
        draft.CompletedAt = null;
        draft.InputTokens = draft.OutputTokens = draft.CacheReadTokens = draft.CacheWriteTokens = 0;
        return draft;
    }

    private static async Task<ProblemHttpResult?> CheckCanDraftAsync(
        Guid chipId, ChipDocsDbContext db, IServiceProvider services, CancellationToken ct)
    {
        if (!NoteEndpoints.AiEnabled(services))
            return TypedResults.Problem(
                "AI drafting isn't set up on the server. Set Ai:ApiKey (user secrets) or ANTHROPIC_API_KEY for the API.",
                statusCode: StatusCodes.Status503ServiceUnavailable);

        if (!await NoteEndpoints.HasDocumentTextAsync(db, chipId, ct))
            return TypedResults.Problem(
                "This chip has no documents to draft from. Attach a datasheet first.",
                statusCode: StatusCodes.Status400BadRequest);

        return null;
    }

    private static async Task<bool> SectionExistsAsync(ChipDocsDbContext db, Guid chipId, string key, CancellationToken ct)
    {
        var templateId = await db.Chips.Where(c => c.Id == chipId).Select(c => c.NoteTemplateId).SingleOrDefaultAsync(ct);
        return await NoteEndpoints.TemplateSectionAsync(db, templateId, key, ct) is not null ||
               await db.ChipNoteSections.AnyAsync(s => s.ChipId == chipId && s.SectionKey == key, ct);
    }
}
