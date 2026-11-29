using ChipDocs.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChipDocs.Data.Configurations;

internal sealed class SummaryConfiguration : IEntityTypeConfiguration<Summary>
{
    public void Configure(EntityTypeBuilder<Summary> b)
    {
        b.ToTable(t => t.HasCheckConstraint(
            "ck_summaries_one_target", "num_nonnulls(chip_id, document_revision_id) = 1"));

        b.Property(s => s.Model).HasMaxLength(100);
        b.Property(s => s.ReviewedBy).HasMaxLength(200);

        b.HasOne(s => s.Chip).WithMany(c => c.Summaries).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(s => s.DocumentRevision).WithMany(r => r.Summaries).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> b)
    {
        b.ToTable(t => t.HasCheckConstraint(
            "ck_notes_has_target", "num_nonnulls(chip_id, document_revision_id) >= 1"));

        b.Property(n => n.Section).HasMaxLength(100);

        b.HasOne(n => n.Chip).WithMany(c => c.Notes).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(n => n.DocumentRevision).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ErratumConfiguration : IEntityTypeConfiguration<Erratum>
{
    public void Configure(EntityTypeBuilder<Erratum> b)
    {
        b.Property(e => e.Reference).HasMaxLength(50);
        b.Property(e => e.Title).HasMaxLength(500);

        b.HasOne(e => e.Chip).WithMany(c => c.Errata).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(e => e.SourceRevision).WithMany()
            .HasForeignKey(e => e.SourceRevisionId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
