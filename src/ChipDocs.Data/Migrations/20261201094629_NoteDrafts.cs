using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChipDocs.Data.Migrations;

/// <inheritdoc />
public partial class _20261201094629_NoteDrafts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "note_section_drafts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                chip_id = table.Column<Guid>(type: "uuid", nullable: false),
                section_key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                markdown = table.Column<string>(type: "text", nullable: true),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                sources = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                input_tokens = table.Column<long>(type: "bigint", nullable: false),
                output_tokens = table.Column<long>(type: "bigint", nullable: false),
                cache_read_tokens = table.Column<long>(type: "bigint", nullable: false),
                cache_write_tokens = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_note_section_drafts", x => x.id);
                table.ForeignKey(
                    name: "fk_note_section_drafts_chips_chip_id",
                    column: x => x.chip_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_note_section_drafts_chip_id_section_key",
            table: "note_section_drafts",
            columns: new[] { "chip_id", "section_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_note_section_drafts_status",
            table: "note_section_drafts",
            column: "status");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "note_section_drafts");
    }
}
