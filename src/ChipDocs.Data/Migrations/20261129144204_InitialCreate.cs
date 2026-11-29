using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace ChipDocs.Data.Migrations;

/// <inheritdoc />
public partial class _20261129144204_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

        migrationBuilder.CreateTable(
            name: "manufacturers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                website = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_manufacturers", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tags", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "chip_families",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                manufacturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chip_families", x => x.id);
                table.ForeignKey(
                    name: "fk_chip_families_manufacturers_manufacturer_id",
                    column: x => x.manufacturer_id,
                    principalTable: "manufacturers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                manufacturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                doc_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_documents", x => x.id);
                table.ForeignKey(
                    name: "fk_documents_manufacturers_manufacturer_id",
                    column: x => x.manufacturer_id,
                    principalTable: "manufacturers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "chips",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                package = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                lifecycle = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                specs = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chips", x => x.id);
                table.ForeignKey(
                    name: "fk_chips_chip_families_family_id",
                    column: x => x.family_id,
                    principalTable: "chip_families",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_revisions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                revision = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                published_on = table.Column<DateOnly>(type: "date", nullable: true),
                source_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                is_current = table.Column<bool>(type: "boolean", nullable: false),
                original_file_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                storage_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                page_count = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_document_revisions_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_tags",
            columns: table => new
            {
                documents_id = table.Column<Guid>(type: "uuid", nullable: false),
                tags_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_tags", x => new { x.documents_id, x.tags_id });
                table.ForeignKey(
                    name: "fk_document_tags_documents_documents_id",
                    column: x => x.documents_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_tags_tags_tags_id",
                    column: x => x.tags_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "chip_documents",
            columns: table => new
            {
                chips_id = table.Column<Guid>(type: "uuid", nullable: false),
                documents_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chip_documents", x => new { x.chips_id, x.documents_id });
                table.ForeignKey(
                    name: "fk_chip_documents_chips_chips_id",
                    column: x => x.chips_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chip_documents_documents_documents_id",
                    column: x => x.documents_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "chip_tags",
            columns: table => new
            {
                chips_id = table.Column<Guid>(type: "uuid", nullable: false),
                tags_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chip_tags", x => new { x.chips_id, x.tags_id });
                table.ForeignKey(
                    name: "fk_chip_tags_chips_chips_id",
                    column: x => x.chips_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chip_tags_tags_tags_id",
                    column: x => x.tags_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_pages",
            columns: table => new
            {
                document_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                page_number = table.Column<int>(type: "integer", nullable: false),
                text = table.Column<string>(type: "text", nullable: false),
                search_vector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true)
                    .Annotation("Npgsql:TsVectorConfig", "english")
                    .Annotation("Npgsql:TsVectorProperties", new[] { "text" })
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_pages", x => new { x.document_revision_id, x.page_number });
                table.ForeignKey(
                    name: "fk_document_pages_document_revisions_document_revision_id",
                    column: x => x.document_revision_id,
                    principalTable: "document_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "errata",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                chip_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                affected_silicon_revisions = table.Column<List<string>>(type: "text[]", nullable: false),
                workaround = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_errata", x => x.id);
                table.ForeignKey(
                    name: "fk_errata_chips_chip_id",
                    column: x => x.chip_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_errata_document_revisions_source_revision_id",
                    column: x => x.source_revision_id,
                    principalTable: "document_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "notes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                chip_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                page_number = table.Column<int>(type: "integer", nullable: true),
                section = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                body_markdown = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notes", x => x.id);
                table.CheckConstraint("ck_notes_has_target", "num_nonnulls(chip_id, document_revision_id) >= 1");
                table.ForeignKey(
                    name: "fk_notes_chips_chip_id",
                    column: x => x.chip_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_notes_document_revisions_document_revision_id",
                    column: x => x.document_revision_id,
                    principalTable: "document_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "summaries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                chip_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                body_markdown = table.Column<string>(type: "text", nullable: false),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reviewed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_summaries", x => x.id);
                table.CheckConstraint("ck_summaries_one_target", "num_nonnulls(chip_id, document_revision_id) = 1");
                table.ForeignKey(
                    name: "fk_summaries_chips_chip_id",
                    column: x => x.chip_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_summaries_document_revisions_document_revision_id",
                    column: x => x.document_revision_id,
                    principalTable: "document_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_chip_documents_documents_id",
            table: "chip_documents",
            column: "documents_id");

        migrationBuilder.CreateIndex(
            name: "ix_chip_families_manufacturer_id_name",
            table: "chip_families",
            columns: new[] { "manufacturer_id", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_chip_tags_tags_id",
            table: "chip_tags",
            column: "tags_id");

        migrationBuilder.CreateIndex(
            name: "ix_chips_family_id",
            table: "chips",
            column: "family_id");

        migrationBuilder.CreateIndex(
            name: "ix_chips_part_number",
            table: "chips",
            column: "part_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_chips_part_number1",
            table: "chips",
            column: "part_number")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_document_pages_search_vector",
            table: "document_pages",
            column: "search_vector")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "ix_document_revisions_document_id",
            table: "document_revisions",
            column: "document_id",
            unique: true,
            filter: "is_current");

        migrationBuilder.CreateIndex(
            name: "ix_document_revisions_document_id_revision",
            table: "document_revisions",
            columns: new[] { "document_id", "revision" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_revisions_sha256",
            table: "document_revisions",
            column: "sha256",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_tags_tags_id",
            table: "document_tags",
            column: "tags_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_manufacturer_id_doc_number",
            table: "documents",
            columns: new[] { "manufacturer_id", "doc_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_errata_chip_id",
            table: "errata",
            column: "chip_id");

        migrationBuilder.CreateIndex(
            name: "ix_errata_source_revision_id",
            table: "errata",
            column: "source_revision_id");

        migrationBuilder.CreateIndex(
            name: "ix_manufacturers_name",
            table: "manufacturers",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_notes_chip_id",
            table: "notes",
            column: "chip_id");

        migrationBuilder.CreateIndex(
            name: "ix_notes_document_revision_id",
            table: "notes",
            column: "document_revision_id");

        migrationBuilder.CreateIndex(
            name: "ix_summaries_chip_id",
            table: "summaries",
            column: "chip_id");

        migrationBuilder.CreateIndex(
            name: "ix_summaries_document_revision_id",
            table: "summaries",
            column: "document_revision_id");

        migrationBuilder.CreateIndex(
            name: "ix_tags_name",
            table: "tags",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "chip_documents");

        migrationBuilder.DropTable(
            name: "chip_tags");

        migrationBuilder.DropTable(
            name: "document_pages");

        migrationBuilder.DropTable(
            name: "document_tags");

        migrationBuilder.DropTable(
            name: "errata");

        migrationBuilder.DropTable(
            name: "notes");

        migrationBuilder.DropTable(
            name: "summaries");

        migrationBuilder.DropTable(
            name: "tags");

        migrationBuilder.DropTable(
            name: "chips");

        migrationBuilder.DropTable(
            name: "document_revisions");

        migrationBuilder.DropTable(
            name: "chip_families");

        migrationBuilder.DropTable(
            name: "documents");

        migrationBuilder.DropTable(
            name: "manufacturers");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
    }
}
