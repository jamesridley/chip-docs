using ChipDocs.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChipDocs.Data.Configurations;

internal sealed class ManufacturerConfiguration : IEntityTypeConfiguration<Manufacturer>
{
    public void Configure(EntityTypeBuilder<Manufacturer> b)
    {
        b.Property(m => m.Name).HasMaxLength(200);
        b.Property(m => m.Website).HasMaxLength(500);
        b.HasIndex(m => m.Name).IsUnique();
    }
}

internal sealed class ChipFamilyConfiguration : IEntityTypeConfiguration<ChipFamily>
{
    public void Configure(EntityTypeBuilder<ChipFamily> b)
    {
        b.Property(f => f.Name).HasMaxLength(200);
        b.HasIndex(f => new { f.ManufacturerId, f.Name }).IsUnique();
        b.HasOne(f => f.Manufacturer).WithMany(m => m.Families).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ChipConfiguration : IEntityTypeConfiguration<Chip>
{
    public void Configure(EntityTypeBuilder<Chip> b)
    {
        b.Property(c => c.PartNumber).HasMaxLength(100);
        b.Property(c => c.Package).HasMaxLength(100);
        b.Property(c => c.Specs).HasColumnType("jsonb");

        b.HasIndex(c => c.PartNumber).IsUnique();

        // Trigram index so "contains" searches (ILIKE '%f407%') stay fast as the catalogue grows.
        b.HasIndex(c => c.PartNumber, "ix_chips_part_number_trgm")
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");

        b.HasOne(c => c.Family).WithMany(f => f.Chips).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(c => c.Documents).WithMany(d => d.Chips).UsingEntity("chip_documents");
        b.HasMany(c => c.Tags).WithMany(t => t.Chips).UsingEntity("chip_tags");
    }
}

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.Property(t => t.Name).HasMaxLength(100);
        b.HasIndex(t => t.Name).IsUnique();
    }
}
