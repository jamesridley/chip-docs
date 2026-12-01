using ChipDocs.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChipDocs.Data;

public class ChipDocsDbContext(DbContextOptions<ChipDocsDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Name of the generated tsvector shadow property on <see cref="DocumentPage"/>. Query it with
    /// <c>EF.Property&lt;NpgsqlTsVector&gt;(page, ChipDocsDbContext.PageSearchVector).Matches(...)</c>.
    /// </summary>
    public const string PageSearchVector = "SearchVector";

    public DbSet<Manufacturer> Manufacturers => Set<Manufacturer>();
    public DbSet<ChipFamily> ChipFamilies => Set<ChipFamily>();
    public DbSet<Chip> Chips => Set<Chip>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentRevision> DocumentRevisions => Set<DocumentRevision>();
    public DbSet<DocumentPage> DocumentPages => Set<DocumentPage>();
    public DbSet<Summary> Summaries => Set<Summary>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<Erratum> Errata => Set<Erratum>();
    public DbSet<NoteTemplate> NoteTemplates => Set<NoteTemplate>();
    public DbSet<NoteTemplateSection> NoteTemplateSections => Set<NoteTemplateSection>();
    public DbSet<ChipNoteSection> ChipNoteSections => Set<ChipNoteSection>();
    public DbSet<NoteSectionDraft> NoteSectionDrafts => Set<NoteSectionDraft>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChipDocsDbContext).Assembly);

        // Optimistic concurrency on every editable table via Postgres's xmin.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(AuditableEntity).IsAssignableFrom(t.ClrType)))
        {
            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(AuditableEntity.Version))
                .IsRowVersion();
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as readable text, not integers.
        configurationBuilder.Properties<ChipLifecycle>().HaveConversion<string>().HaveMaxLength(40);
        configurationBuilder.Properties<DocumentType>().HaveConversion<string>().HaveMaxLength(40);
        configurationBuilder.Properties<SummarySource>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<NoteSource>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<DraftStatus>().HaveConversion<string>().HaveMaxLength(20);
    }
}
