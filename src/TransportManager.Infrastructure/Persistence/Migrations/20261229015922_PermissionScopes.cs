using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransportManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229015922_PermissionScopes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "data_scope",
            schema: "core",
            table: "users",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<List<string>>(
            name: "denied_permissions",
            schema: "core",
            table: "users",
            type: "text[]",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.AddColumn<List<string>>(
            name: "granted_permissions",
            schema: "core",
            table: "users",
            type: "text[]",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.AddColumn<int>(
            name: "data_scope",
            schema: "core",
            table: "roles",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        // Quyền tách nhỏ: vai trò đang có quyền gốc được cấp quyền mới, giữ nguyên khả năng như trước khi tách
        foreach (var (from, to) in new[] { ("order.manage", "order.cancel"), ("dispatch.manage", "dispatch.approve"), ("finance.manage", "finance.approve"), ("report.view", "report.export"), ("admin.roles", "report.design") })
            migrationBuilder.Sql($"UPDATE core.roles SET permissions = array_append(permissions, '{to}') WHERE '{from}' = ANY(permissions) AND NOT '{to}' = ANY(permissions);");
        // Phiên đăng nhập cũ chưa có phạm vi dữ liệu: buộc đăng nhập lại một lần
        migrationBuilder.Sql("UPDATE core.users SET security_stamp = security_stamp + 1;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "data_scope",
            schema: "core",
            table: "users");

        migrationBuilder.DropColumn(
            name: "denied_permissions",
            schema: "core",
            table: "users");

        migrationBuilder.DropColumn(
            name: "granted_permissions",
            schema: "core",
            table: "users");

        migrationBuilder.DropColumn(
            name: "data_scope",
            schema: "core",
            table: "roles");
    }
}
