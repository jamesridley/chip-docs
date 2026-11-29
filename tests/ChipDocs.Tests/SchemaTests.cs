using System.Security.Cryptography;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using ChipDocs.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NpgsqlTypes;

namespace ChipDocs.Tests;

/// <summary>Checks the Postgres-specific parts of the schema: row versions, full-text search, constraints.</summary>
[Collection(ApiCollection.Name)]
public sealed class SchemaTests(ApiFixture fixture)
{
    [Fact]
    public async Task Saving_a_stale_copy_is_rejected()
    {
        using var scopeA = fixture.Factory.Services.CreateScope();
        using var scopeB = fixture.Factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ChipDocsDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<ChipDocsDbContext>();

        var manufacturer = new Manufacturer { Name = $"Concurrency Co {Guid.NewGuid():N}" };
        dbA.Add(manufacturer);
        await dbA.SaveChangesAsync();

        var copyB = await dbB.Manufacturers.SingleAsync(m => m.Id == manufacturer.Id);

        manufacturer.Website = "https://a.example";
        await dbA.SaveChangesAsync();

        copyB.Website = "https://b.example";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
    }

    [Fact]
    public async Task Audit_timestamps_are_filled_on_save()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();

        var manufacturer = new Manufacturer { Name = $"Audit Co {Guid.NewGuid():N}" };
        db.Add(manufacturer);
        await db.SaveChangesAsync();

        Assert.NotEqual(default, manufacturer.CreatedAt);
        Assert.Equal(manufacturer.CreatedAt, manufacturer.UpdatedAt);
        Assert.NotEqual(0u, manufacturer.Version);
    }

    [Fact]
    public async Task Document_pages_are_full_text_searchable()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();
        var revision = NewRevision(out _);
        revision.Pages.Add(new DocumentPage { PageNumber = 812, Text = "The DMA2 controller cannot access the CCM RAM region." });
        revision.Pages.Add(new DocumentPage { PageNumber = 813, Text = "Clock tree configuration and PLL settings." });
        db.Add(revision);
        await db.SaveChangesAsync();

        var hits = await db.DocumentPages
            .Where(p => p.DocumentRevisionId == revision.Id &&
                        EF.Property<NpgsqlTsVector>(p, ChipDocsDbContext.PageSearchVector)
                            .Matches(EF.Functions.WebSearchToTsQuery("english", "controllers accessing RAM")))
            .Select(p => p.PageNumber)
            .ToListAsync();

        Assert.Equal([812], hits);
    }

    [Fact]
    public async Task Only_one_revision_per_document_can_be_current()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();
        var first = NewRevision(out var document);
        db.Add(first);
        await db.SaveChangesAsync();

        db.Add(new DocumentRevision
        {
            Document = document,
            Revision = "Rev 2",
            IsCurrent = true,
            OriginalFileName = "rm-rev2.pdf",
            StoragePath = "zz/rev2.pdf",
            Sha256 = RandomSha256(),
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Summary_must_target_exactly_one_thing()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();

        db.Add(new Summary { BodyMarkdown = "Summary attached to nothing" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private static DocumentRevision NewRevision(out Document document)
    {
        var suffix = Guid.NewGuid().ToString("N");
        document = new Document
        {
            Manufacturer = new Manufacturer { Name = $"Docs Co {suffix}" },
            Type = DocumentType.ReferenceManual,
            Title = "Test reference manual",
            DocNumber = $"RM-{suffix[..8]}",
        };

        return new DocumentRevision
        {
            Document = document,
            Revision = "Rev 1",
            IsCurrent = true,
            OriginalFileName = "rm.pdf",
            StoragePath = "ab/rev1.pdf",
            Sha256 = RandomSha256(),
            PageCount = 2,
        };
    }

    private static string RandomSha256() =>
        Convert.ToHexStringLower(SHA256.HashData(Guid.NewGuid().ToByteArray()));
}
