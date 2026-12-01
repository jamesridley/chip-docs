using ChipDocs.Contracts.Notes;
using ChipDocs.Data;
using Microsoft.EntityFrameworkCore;

namespace ChipDocs.Api.Notes;

/// <summary>Works out where [[links]] in notes point.</summary>
public sealed class LinkResolver(ChipDocsDbContext db)
{
    /// <summary>Resolves every link in the given note text, keyed by link target.</summary>
    public async Task<Dictionary<string, LinkTarget>> ResolveAllAsync(
        IEnumerable<string> markdown, Guid? contextChipId, CancellationToken ct)
    {
        var result = new Dictionary<string, LinkTarget>(StringComparer.OrdinalIgnoreCase);
        foreach (var link in markdown.SelectMany(WikiLinks.Find))
        {
            if (!result.ContainsKey(link.Target))
            {
                result[link.Target] = await ResolveAsync(link, contextChipId, ct);
            }
        }

        return result;
    }

    /// <summary>
    /// A link without a page is a chip if a part number matches, otherwise page 1 of a document.
    /// Documents match by doc number, then exact title, then title prefix; documents attached to
    /// <paramref name="contextChipId"/> win ties.
    /// </summary>
    public async Task<LinkTarget> ResolveAsync(WikiLink link, Guid? contextChipId, CancellationToken ct)
    {
        if (link.Page is null)
        {
            var partNumber = link.Name.ToUpperInvariant();
            var chip = await db.Chips.AsNoTracking()
                .Where(c => c.PartNumber == partNumber)
                .Select(c => new { c.Id, c.PartNumber })
                .FirstOrDefaultAsync(ct);
            if (chip is not null)
            {
                return new LinkTarget(LinkKinds.Chip, ChipId: chip.Id, PartNumber: chip.PartNumber);
            }
        }

        var name = link.Name;
        var prefix = EscapeLike(name) + "%";
        var candidates = await db.Documents.AsNoTracking()
            .Where(d => (d.DocNumber != null && EF.Functions.ILike(d.DocNumber, EscapeLike(name), @"\")) ||
                        EF.Functions.ILike(d.Title, prefix, @"\"))
            .Select(d => new
            {
                d.Title,
                d.DocNumber,
                OnContextChip = contextChipId != null && d.Chips.Any(c => c.Id == contextChipId),
                Revision = d.Revisions
                    .OrderByDescending(r => r.IsCurrent)
                    .ThenByDescending(r => r.CreatedAt)
                    .Select(r => new { r.Id, r.PageCount })
                    .FirstOrDefault(),
            })
            .Take(50)
            .ToListAsync(ct);

        var best = candidates
            .Where(c => c.Revision is not null)
            .OrderByDescending(c => string.Equals(c.DocNumber, name, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => string.Equals(c.Title, name, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => c.OnContextChip)
            .ThenBy(c => c.Title.Length)
            .FirstOrDefault();

        if (best is null)
        {
            return new LinkTarget(LinkKinds.Missing);
        }

        var page = Math.Clamp(link.Page ?? 1, 1, Math.Max(1, best.Revision!.PageCount));
        return new LinkTarget(LinkKinds.Page, RevisionId: best.Revision.Id, DocumentTitle: best.Title, Page: page);
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
