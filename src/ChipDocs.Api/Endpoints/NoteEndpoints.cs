using ChipDocs.Api.Notes;
using ChipDocs.Contracts.Notes;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChipDocs.Api.Endpoints;

/// <summary>Note templates, chip notes (one Markdown body per template section), links and backlinks.</summary>
public static class NoteEndpoints
{
    private const int MaxSectionLength = 200_000;

    public static IEndpointRouteBuilder MapNoteEndpoints(this IEndpointRouteBuilder app)
    {
        var templates = app.MapGroup("/api/note-templates").WithTags("Note templates");
        templates.MapGet("/", ListTemplates);
        templates.MapGet("/{id:guid}", GetTemplate);
        templates.MapPost("/", CreateTemplate);
        templates.MapPut("/{id:guid}", UpdateTemplate);
        templates.MapDelete("/{id:guid}", DeleteTemplate);

        var notes = app.MapGroup("/api/chips/{id:guid}").WithTags("Chip notes");
        notes.MapGet("/note", GetNote);
        notes.MapPut("/note/sections/{key}", SaveSection);
        notes.MapPut("/note/template", SetTemplate);
        notes.MapGet("/backlinks", GetBacklinks);

        app.MapGet("/api/links/resolve", ResolveLink).WithTags("Chip notes");
        return app;
    }

    // ---- Templates ----

    private static async Task<Ok<List<NoteTemplateListItem>>> ListTemplates(ChipDocsDbContext db, CancellationToken ct)
    {
        var templates = await db.NoteTemplates
            .OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name)
            .Select(t => new NoteTemplateListItem(
                t.Id,
                t.Name,
                t.IsDefault,
                t.Sections.Count,
                t.Chips.Count + (t.IsDefault ? db.Chips.Count(c => c.NoteTemplateId == null) : 0)))
            .ToListAsync(ct);
        return TypedResults.Ok(templates);
    }

    private static async Task<Results<Ok<NoteTemplateDetails>, NotFound>> GetTemplate(
        Guid id, ChipDocsDbContext db, CancellationToken ct)
    {
        var template = await db.NoteTemplates.AsNoTracking().Include(t => t.Sections)
            .SingleOrDefaultAsync(t => t.Id == id, ct);
        return template is null ? TypedResults.NotFound() : TypedResults.Ok(ToDetails(template));
    }

    private static async Task<Results<Created<NoteTemplateDetails>, ValidationProblem, Conflict<string>>> CreateTemplate(
        SaveNoteTemplateRequest request, ChipDocsDbContext db, CancellationToken ct)
    {
        var parsed = NoteTemplateMarkdown.Parse(request.Markdown, out var errors);
        if (parsed is null)
            return MarkdownErrors(errors);

        if (await NameTakenAsync(db, parsed.Name, exceptId: null, ct))
            return TypedResults.Conflict($"There's already a template called \"{parsed.Name}\".");

        var template = new NoteTemplate { Name = parsed.Name, Description = parsed.Description };
        ApplySections(template, parsed);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.IsDefault)
        {
            await ClearDefaultAsync(db, ct);
            template.IsDefault = true;
        }

        db.NoteTemplates.Add(template);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return TypedResults.Conflict($"There's already a template called \"{parsed.Name}\".");
        }

        await transaction.CommitAsync(ct);
        return TypedResults.Created($"/api/note-templates/{template.Id}", ToDetails(template));
    }

    private static async Task<Results<Ok<NoteTemplateDetails>, NotFound, ValidationProblem, Conflict<string>>> UpdateTemplate(
        Guid id, SaveNoteTemplateRequest request, ChipDocsDbContext db, CancellationToken ct)
    {
        var parsed = NoteTemplateMarkdown.Parse(request.Markdown, out var errors);
        if (parsed is null)
            return MarkdownErrors(errors);

        var template = await db.NoteTemplates.Include(t => t.Sections).SingleOrDefaultAsync(t => t.Id == id, ct);
        if (template is null)
            return TypedResults.NotFound();

        if (request.Version is not { } version)
            return Problem(nameof(request.Version), "Send the version of the template you edited.");

        if (template.IsDefault && !request.IsDefault)
            return Problem(nameof(request.IsDefault),
                "There must always be a default template. Make another template the default instead.");

        if (await NameTakenAsync(db, parsed.Name, exceptId: id, ct))
            return TypedResults.Conflict($"There's already a template called \"{parsed.Name}\".");

        // Compare against the version the user edited, and always write the row so its version moves on.
        db.Entry(template).Property(t => t.Version).OriginalValue = version;
        db.Entry(template).State = EntityState.Modified;
        template.Name = parsed.Name;
        template.Description = parsed.Description;
        ApplySections(template, parsed);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.IsDefault && !template.IsDefault)
        {
            await ClearDefaultAsync(db, ct);
            template.IsDefault = true;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Conflict("Someone else changed this template since you opened it. Reload it to see their changes.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return TypedResults.Conflict($"There's already a template called \"{parsed.Name}\".");
        }

        await transaction.CommitAsync(ct);
        return TypedResults.Ok(ToDetails(template));
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> DeleteTemplate(
        Guid id, ChipDocsDbContext db, CancellationToken ct)
    {
        var template = await db.NoteTemplates.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct);
        if (template is null)
            return TypedResults.NotFound();

        if (template.IsDefault)
            return Problem("id", "Make another template the default before deleting this one.");

        // Chips that used it fall back to the default template; their saved sections are kept.
        await db.NoteTemplates.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Updates sections in place by key, so keys stay unique throughout the save.</summary>
    private static void ApplySections(NoteTemplate template, ParsedNoteTemplate parsed)
    {
        var wanted = parsed.Sections.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        template.Sections.RemoveAll(s => !wanted.Contains(s.Key));

        for (var i = 0; i < parsed.Sections.Count; i++)
        {
            var source = parsed.Sections[i];
            var section = template.Sections.FirstOrDefault(s => s.Key == source.Key);
            if (section is null)
            {
                section = new NoteTemplateSection { Key = source.Key, Heading = source.Heading };
                template.Sections.Add(section);
            }

            section.Heading = source.Heading;
            section.Guidance = source.Guidance;
            section.SortOrder = i;
        }
    }

    private static NoteTemplateDetails ToDetails(NoteTemplate t)
    {
        var sections = t.Sections.OrderBy(s => s.SortOrder)
            .Select(s => new NoteTemplateSectionItem(s.Key, s.Heading, s.Guidance))
            .ToList();
        return new NoteTemplateDetails(
            t.Id, t.Name, t.Description, t.IsDefault,
            NoteTemplateMarkdown.Format(t.Name, t.Description, sections),
            sections, t.Version);
    }

    private static Task<bool> NameTakenAsync(ChipDocsDbContext db, string name, Guid? exceptId, CancellationToken ct) =>
        db.NoteTemplates.AnyAsync(t => t.Id != exceptId && EF.Functions.ILike(t.Name, EscapeLike(name), @"\"), ct);

    private static Task<int> ClearDefaultAsync(ChipDocsDbContext db, CancellationToken ct) =>
        db.NoteTemplates.Where(t => t.IsDefault).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDefault, false), ct);

    // ---- Chip notes ----

    private static async Task<Results<Ok<ChipNote>, NotFound>> GetNote(
        Guid id, ChipDocsDbContext db, LinkResolver links, CancellationToken ct)
    {
        var note = await BuildNoteAsync(id, db, links, ct);
        return note is null ? TypedResults.NotFound() : TypedResults.Ok(note);
    }

    private static async Task<Results<Ok<ChipNoteSectionItem>, NotFound, ValidationProblem, Conflict<ChipNoteSectionItem>>> SaveSection(
        Guid id, string key, SaveNoteSectionRequest request, ChipDocsDbContext db, CancellationToken ct)
    {
        if (!NoteTemplateMarkdown.IsValidKey(key))
            return Problem(nameof(key), "That isn't a valid section key.");

        var body = (request.BodyMarkdown ?? "").Replace("\r\n", "\n").TrimEnd();
        if (body.Length > MaxSectionLength)
            return Problem(nameof(request.BodyMarkdown), $"A section can be at most {MaxSectionLength:N0} characters.");

        var chip = await db.Chips.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.NoteTemplateId }).SingleOrDefaultAsync(ct);
        if (chip is null)
            return TypedResults.NotFound();

        var templateSection = await TemplateSectionAsync(db, chip.NoteTemplateId, key, ct);
        var section = await db.ChipNoteSections.SingleOrDefaultAsync(s => s.ChipId == id && s.SectionKey == key, ct);
        if (section is null && templateSection is null)
            return TypedResults.NotFound();

        if (section is null)
        {
            section = new ChipNoteSection { ChipId = id, SectionKey = key, Heading = templateSection!.Heading, BodyMarkdown = body };
            db.ChipNoteSections.Add(section);
        }
        else
        {
            if (request.Version != section.Version)
                return TypedResults.Conflict(ToItem(key, templateSection, section));

            db.Entry(section).Property(s => s.Version).OriginalValue = request.Version.Value;
            section.BodyMarkdown = body;
            section.Heading = templateSection?.Heading ?? section.Heading;
            if (section.Source == NoteSource.Ai)
                section.Source = NoteSource.AiEdited;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException ||
                                   ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Someone else saved this section first; send back what they wrote.
            db.ChangeTracker.Clear();
            var current = await db.ChipNoteSections.AsNoTracking()
                .SingleAsync(s => s.ChipId == id && s.SectionKey == key, ct);
            return TypedResults.Conflict(ToItem(key, templateSection, current));
        }

        return TypedResults.Ok(ToItem(key, templateSection, section));
    }

    private static async Task<Results<Ok<ChipNote>, NotFound, ValidationProblem>> SetTemplate(
        Guid id, SetNoteTemplateRequest request, ChipDocsDbContext db, LinkResolver links, CancellationToken ct)
    {
        var chip = await db.Chips.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (chip is null)
            return TypedResults.NotFound();

        if (request.TemplateId is { } templateId && !await db.NoteTemplates.AnyAsync(t => t.Id == templateId, ct))
            return Problem(nameof(request.TemplateId), "That template doesn't exist.");

        chip.NoteTemplateId = request.TemplateId;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok((await BuildNoteAsync(id, db, links, ct))!);
    }

    private static async Task<Results<Ok<List<Backlink>>, NotFound>> GetBacklinks(
        Guid id, ChipDocsDbContext db, CancellationToken ct)
    {
        var partNumber = await db.Chips.Where(c => c.Id == id).Select(c => c.PartNumber).SingleOrDefaultAsync(ct);
        if (partNumber is null)
            return TypedResults.NotFound();

        var plain = $"%[[{EscapeLike(partNumber)}]]%";
        var labelled = $"%[[{EscapeLike(partNumber)}|%";
        var backlinks = await db.ChipNoteSections
            .Where(s => s.ChipId != id &&
                        (EF.Functions.ILike(s.BodyMarkdown, plain, @"\") || EF.Functions.ILike(s.BodyMarkdown, labelled, @"\")))
            .OrderBy(s => s.Chip.PartNumber).ThenBy(s => s.Heading)
            .Select(s => new Backlink(s.ChipId, s.Chip.PartNumber, s.SectionKey, s.Heading))
            .ToListAsync(ct);
        return TypedResults.Ok(backlinks);
    }

    /// <summary>Resolves one [[link]] typed while editing, before the section has been saved.</summary>
    private static async Task<Results<Ok<LinkTarget>, ValidationProblem>> ResolveLink(
        string target, Guid? chipId, LinkResolver links, CancellationToken ct)
    {
        var link = WikiLinks.Parse(target, null);
        return link is null
            ? Problem(nameof(target), "That isn't a valid link target.")
            : TypedResults.Ok(await links.ResolveAsync(link, chipId, ct));
    }

    private static async Task<ChipNote?> BuildNoteAsync(Guid id, ChipDocsDbContext db, LinkResolver links, CancellationToken ct)
    {
        var chip = await db.Chips.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.Id, c.PartNumber, c.NoteTemplateId }).SingleOrDefaultAsync(ct);
        if (chip is null)
            return null;

        var template = await LoadTemplateAsync(db, chip.NoteTemplateId, ct);
        if (template is null)
        {
            await NoteTemplateSeeder.EnsureDefaultTemplateAsync(db, ct);
            template = await LoadTemplateAsync(db, chip.NoteTemplateId, ct)
                       ?? throw new InvalidOperationException("No default note template.");
        }

        var saved = await db.ChipNoteSections.AsNoTracking().Where(s => s.ChipId == id).ToListAsync(ct);
        var savedByKey = saved.ToDictionary(s => s.SectionKey, StringComparer.Ordinal);
        var templateKeys = template.Sections.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);

        var sections = template.Sections
            .OrderBy(s => s.SortOrder)
            .Select(s => ToItem(s.Key, s, savedByKey.GetValueOrDefault(s.Key)))
            .ToList();

        // Sections the template no longer has are still shown, after the rest, if they have content.
        sections.AddRange(saved
            .Where(s => !templateKeys.Contains(s.SectionKey) && s.BodyMarkdown.Length > 0)
            .OrderBy(s => s.Heading)
            .Select(s => ToItem(s.SectionKey, null, s)));

        var linkTargets = await links.ResolveAllAsync(saved.Select(s => s.BodyMarkdown), id, ct);
        return new ChipNote(chip.Id, chip.PartNumber, template.Id, template.Name, sections, linkTargets);
    }

    private static Task<NoteTemplate?> LoadTemplateAsync(ChipDocsDbContext db, Guid? templateId, CancellationToken ct) =>
        db.NoteTemplates.AsNoTracking().Include(t => t.Sections)
            .Where(t => templateId != null ? t.Id == templateId : t.IsDefault)
            .SingleOrDefaultAsync(ct);

    private static Task<NoteTemplateSection?> TemplateSectionAsync(
        ChipDocsDbContext db, Guid? templateId, string key, CancellationToken ct) =>
        db.NoteTemplateSections.AsNoTracking()
            .Where(s => s.Key == key && (templateId != null ? s.TemplateId == templateId : s.Template.IsDefault))
            .SingleOrDefaultAsync(ct);

    private static ChipNoteSectionItem ToItem(string key, NoteTemplateSection? templateSection, ChipNoteSection? saved) => new(
        key,
        templateSection?.Heading ?? saved?.Heading ?? key,
        templateSection?.Guidance,
        InTemplate: templateSection is not null,
        saved?.BodyMarkdown ?? "",
        (saved?.Source ?? NoteSource.Manual).ToString(),
        saved?.UpdatedAt,
        saved?.UpdatedBy,
        saved?.Version);

    private static ValidationProblem MarkdownErrors(IReadOnlyList<string> errors) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Markdown"] = errors.ToArray() });

    private static ValidationProblem Problem(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
