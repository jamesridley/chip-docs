using ChipDocs.Contracts.Notes;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChipDocs.Api.Notes;

/// <summary>Makes sure there's always a default note template.</summary>
public static class NoteTemplateSeeder
{
    public const string DefaultTemplateMarkdown = """
        # Default
        Sections every chip note starts with. Edit them to suit the team.

        ## Overview {#overview}
        What the part is and what we use it for, in two or three sentences.

        ## Key specs {#key-specs}
        The numbers that matter for our designs: supply range, interfaces, memory, temperature range.

        ## Power & supply {#power}
        Supply ranges, power-up and reset sequencing, decoupling, current-draw surprises.

        ## Interfaces {#interfaces}
        Buses and protocols, default settings, pins we use and pins to avoid.

        ## Gotchas {#gotchas}
        Anything surprising or easy to get wrong. Link the source page, e.g. [[RM0090#p812]].

        ## Errata & workarounds {#errata}
        Silicon issues that affect our designs and how we work around them.

        ## Other notes {#other}
        Anything else worth knowing.
        """;

    public static async Task EnsureDefaultTemplateAsync(ChipDocsDbContext db, CancellationToken ct = default)
    {
        if (await db.NoteTemplates.AnyAsync(t => t.IsDefault, ct))
        {
            return;
        }

        // Promote an existing template if there is one; otherwise create the starter template.
        var existing = await db.NoteTemplates.OrderBy(t => t.Name).FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            existing.IsDefault = true;
        }
        else
        {
            var parsed = NoteTemplateMarkdown.Parse(DefaultTemplateMarkdown, out _)!;
            var template = new NoteTemplate { Name = parsed.Name, Description = parsed.Description, IsDefault = true };
            template.Sections.AddRange(parsed.Sections.Select((s, i) => new NoteTemplateSection
            {
                Key = s.Key, Heading = s.Heading, Guidance = s.Guidance, SortOrder = i,
            }));
            db.NoteTemplates.Add(template);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another API instance seeded it at the same moment.
        }
    }
}
