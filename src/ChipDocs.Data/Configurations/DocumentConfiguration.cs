using ChipDocs.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;

namespace ChipDocs.Data.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.Property(d => d.Title).HasMaxLength(500);
        b.Property(d => d.DocNumber).HasMaxLength(100);

        // Postgres treats NULLs as distinct, so documents without a number don't collide.
        b.HasIndex(d => new { d.ManufacturerId, d.DocNumber }).IsUnique();

        b.HasOne(d => d.Manufacturer).WithMany(m => m.Documents).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(d => d.Tags).WithMany(t => t.Documents).UsingEntity("document_tags");
    }
}

internal sealed class DocumentRevisionConfiguration : IEntityTypeConfiguration<DocumentRevision>
{
    public void Configure(EntityTypeBuilder<DocumentRevision> b)
    {
        b.Property(r => r.Revision).HasMaxLength(50);
        b.Property(r => r.SourceUrl).HasMaxLength(2000);
        b.Property(r => r.OriginalFileName).HasMaxLength(500);
        b.Property(r => r.StoragePath).HasMaxLength(500);
        b.Property(r => r.Sha256).HasMaxLength(64);

        b.HasIndex(r => r.Sha256).IsUnique();
        b.HasIndex(r => new { r.DocumentId, r.Revision }).IsUnique();

        // At most one current revision per document.
        b.HasIndex(r => r.DocumentId, "ix_document_revisions_one_current")
            .IsUnique()
            .HasFilter("is_current");

        b.HasOne(r => r.Document).WithMany(d => d.Revisions).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DocumentPageConfiguration : IEntityTypeConfiguration<DocumentPage>
{
    public void Configure(EntityTypeBuilder<DocumentPage> b)
    {
        b.HasKey(p => new { p.DocumentRevisionId, p.PageNumber });
        b.HasOne(p => p.DocumentRevision).WithMany(r => r.Pages).OnDelete(DeleteBehavior.Cascade);

        // Postgres keeps this tsvector up to date from Text; the GIN index makes full-text search fast.
        b.Property<NpgsqlTsVector>(ChipDocsDbContext.PageSearchVector)
            .IsGeneratedTsVectorColumn("english", nameof(DocumentPage.Text));
        b.HasIndex(ChipDocsDbContext.PageSearchVector).HasMethod("gin");
    }
}
