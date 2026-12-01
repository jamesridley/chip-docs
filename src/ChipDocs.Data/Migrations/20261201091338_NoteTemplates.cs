using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChipDocs.Data.Migrations;

/// <inheritdoc />
public partial class _20261201091338_NoteTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "note_template_id",
            table: "chips",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "chip_note_sections",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                chip_id = table.Column<Guid>(type: "uuid", nullable: false),
                section_key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                heading = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                body_markdown = table.Column<string>(type: "text", nullable: false),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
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
                table.PrimaryKey("pk_chip_note_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_chip_note_sections_chips_chip_id",
                    column: x => x.chip_id,
                    principalTable: "chips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "note_templates",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_note_templates", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "note_template_sections",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                template_id = table.Column<Guid>(type: "uuid", nullable: false),
                key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                heading = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                guidance = table.Column<string>(type: "text", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_note_template_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_note_template_sections_note_templates_template_id",
                    column: x => x.template_id,
                    principalTable: "note_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_chips_note_template_id",
            table: "chips",
            column: "note_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_chip_note_sections_chip_id_section_key",
            table: "chip_note_sections",
            columns: new[] { "chip_id", "section_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_note_template_sections_template_id_key",
            table: "note_template_sections",
            columns: new[] { "template_id", "key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_note_templates_is_default",
            table: "note_templates",
            column: "is_default",
            unique: true,
            filter: "is_default");

        migrationBuilder.CreateIndex(
            name: "ix_note_templates_name",
            table: "note_templates",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_chips_note_templates_note_template_id",
            table: "chips",
            column: "note_template_id",
            principalTable: "note_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_chips_note_templates_note_template_id",
            table: "chips");

        migrationBuilder.DropTable(
            name: "chip_note_sections");

        migrationBuilder.DropTable(
            name: "note_template_sections");

        migrationBuilder.DropTable(
            name: "note_templates");

        migrationBuilder.DropIndex(
            name: "ix_chips_note_template_id",
            table: "chips");

        migrationBuilder.DropColumn(
            name: "note_template_id",
            table: "chips");
    }
}
