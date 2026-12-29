using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransportManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229011818_UserPreferencesAndActivityLog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "action",
            schema: "core",
            table: "audit_log",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AddColumn<string>(
            name: "ip_address",
            schema: "core",
            table: "audit_log",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "user_preferences",
            schema: "core",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                value = table.Column<string>(type: "jsonb", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_preferences", x => new { x.user_id, x.key });
                table.ForeignKey(
                    name: "fk_user_preferences_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_log_user_id_at",
            schema: "core",
            table: "audit_log",
            columns: new[] { "user_id", "at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "user_preferences",
            schema: "core");

        migrationBuilder.DropIndex(
            name: "ix_audit_log_user_id_at",
            schema: "core",
            table: "audit_log");

        migrationBuilder.DropColumn(
            name: "ip_address",
            schema: "core",
            table: "audit_log");

        migrationBuilder.AlterColumn<string>(
            name: "action",
            schema: "core",
            table: "audit_log",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30);
    }
}
