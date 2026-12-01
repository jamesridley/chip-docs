using ChipDocs.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChipDocs.Data.Configurations;

internal sealed class NoteTemplateConfiguration : IEntityTypeConfiguration<NoteTemplate>
{
    public void Configure(EntityTypeBuilder<NoteTemplate> b)
    {
        b.Property(t => t.Name).HasMaxLength(200);
        b.HasIndex(t => t.Name).IsUnique();

        // Exactly one default is enforced in code; this makes two impossible.
        b.HasIndex(t => t.IsDefault, "ix_note_templates_one_default")
            .IsUnique()
            .HasFilter("is_default");

        b.HasMany(t => t.Sections).WithOne(s => s.Template).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(t => t.Chips).WithOne(c => c.NoteTemplate)
            .HasForeignKey(c => c.NoteTemplateId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class NoteTemplateSectionConfiguration : IEntityTypeConfiguration<NoteTemplateSection>
{
    public void Configure(EntityTypeBuilder<NoteTemplateSection> b)
    {
        b.Property(s => s.Key).HasMaxLength(50);
        b.Property(s => s.Heading).HasMaxLength(200);
        b.HasIndex(s => new { s.TemplateId, s.Key }).IsUnique();
    }
}

internal sealed class NoteSectionDraftConfiguration : IEntityTypeConfiguration<NoteSectionDraft>
{
    public void Configure(EntityTypeBuilder<NoteSectionDraft> b)
    {
        b.Property(d => d.SectionKey).HasMaxLength(50);
        b.Property(d => d.Model).HasMaxLength(100);
        b.Property(d => d.Error).HasMaxLength(2000);
        b.Property(d => d.Sources).HasMaxLength(2000);
        b.HasIndex(d => new { d.ChipId, d.SectionKey }).IsUnique();
        b.HasIndex(d => d.Status);
        b.HasOne(d => d.Chip).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ChipNoteSectionConfiguration : IEntityTypeConfiguration<ChipNoteSection>
{
    public void Configure(EntityTypeBuilder<ChipNoteSection> b)
    {
        b.Property(s => s.SectionKey).HasMaxLength(50);
        b.Property(s => s.Heading).HasMaxLength(200);
        b.Property(s => s.Model).HasMaxLength(100);
        b.Property(s => s.ReviewedBy).HasMaxLength(200);
        b.HasIndex(s => new { s.ChipId, s.SectionKey }).IsUnique();
        b.HasOne(s => s.Chip).WithMany(c => c.NoteSections).OnDelete(DeleteBehavior.Cascade);
    }
}
