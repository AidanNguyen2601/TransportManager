using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TransportManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261224100959_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "core");

        migrationBuilder.EnsureSchema(
            name: "sales");

        migrationBuilder.EnsureSchema(
            name: "finance");

        migrationBuilder.EnsureSchema(
            name: "forwarding");

        migrationBuilder.EnsureSchema(
            name: "catalog");

        migrationBuilder.EnsureSchema(
            name: "fleet");

        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:btree_gist", ",,")
            .Annotation("Npgsql:PostgresExtension:unaccent", ",,");

        migrationBuilder.CreateTable(
            name: "attachments",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                content_type = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_attachments", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "audit_log",
            schema: "core",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_name = table.Column<string>(type: "text", nullable: true),
                action = table.Column<string>(type: "text", nullable: false),
                entity_type = table.Column<string>(type: "text", nullable: false),
                entity_id = table.Column<string>(type: "text", nullable: false),
                changes = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_log", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "departments",
            schema: "catalog",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                head_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                phone = table.Column<string>(type: "text", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_departments", x => x.id);
                table.ForeignKey(
                    name: "fk_departments_departments_parent_id",
                    column: x => x.parent_id,
                    principalSchema: "catalog",
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "exchange_rates",
            schema: "catalog",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                rate = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_exchange_rates", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "items",
            schema: "catalog",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<int>(type: "integer", nullable: false),
                code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                name = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_items", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "locations",
            schema: "catalog",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                name = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                zone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                address = table.Column<string>(type: "text", nullable: true),
                contact_name = table.Column<string>(type: "text", nullable: true),
                phone = table.Column<string>(type: "text", nullable: true),
                lat = table.Column<double>(type: "double precision", nullable: true),
                lng = table.Column<double>(type: "double precision", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_locations", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "notifications",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                message = table.Column<string>(type: "text", nullable: false),
                link = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                module = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                dedup_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                read_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notifications", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "number_sequences",
            schema: "core",
            columns: table => new
            {
                key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                value = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_number_sequences", x => x.key);
            });

        migrationBuilder.CreateTable(
            name: "partners",
            schema: "catalog",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                is_customer = table.Column<bool>(type: "boolean", nullable: false),
                carrier = table.Column<int>(type: "integer", nullable: false),
                tax_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                address = table.Column<string>(type: "text", nullable: true),
                contact_name = table.Column<string>(type: "text", nullable: true),
                phone = table.Column<string>(type: "text", nullable: true),
                email = table.Column<string>(type: "text", nullable: true),
                bank_account = table.Column<string>(type: "text", nullable: true),
                credit_limit = table.Column<decimal>(type: "numeric(16,0)", precision: 16, scale: 0, nullable: false),
                payment_term_days = table.Column<int>(type: "integer", nullable: false),
                sales_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_partners", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "positions",
            schema: "catalog",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                level = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_positions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "roles",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                is_system = table.Column<bool>(type: "boolean", nullable: false),
                permissions = table.Column<List<string>>(type: "text[]", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_roles", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "settings",
            schema: "core",
            columns: table => new
            {
                key = table.Column<string>(type: "text", nullable: false),
                value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_settings", x => x.key);
            });

        migrationBuilder.CreateTable(
            name: "vehicles",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                type = table.Column<string>(type: "text", nullable: false),
                brand = table.Column<string>(type: "text", nullable: true),
                year = table.Column<int>(type: "integer", nullable: true),
                payload_kg = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: false),
                volume_cbm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                is_reefer = table.Column<bool>(type: "boolean", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                odometer_km = table.Column<int>(type: "integer", nullable: false),
                fuel_norm = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                inspection_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                insurance_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                badge_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_vehicles", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "orders",
            schema: "sales",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                tracking_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                customer_ref = table.Column<string>(type: "text", nullable: true),
                mode = table.Column<int>(type: "integer", nullable: false),
                direction = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                origin_id = table.Column<Guid>(type: "uuid", nullable: true),
                pickup_address = table.Column<string>(type: "text", nullable: false),
                pickup_contact = table.Column<string>(type: "text", nullable: true),
                pickup_phone = table.Column<string>(type: "text", nullable: true),
                pickup_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                destination_id = table.Column<Guid>(type: "uuid", nullable: true),
                delivery_address = table.Column<string>(type: "text", nullable: false),
                consignee_name = table.Column<string>(type: "text", nullable: true),
                consignee_phone = table.Column<string>(type: "text", nullable: true),
                delivery_due = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                incoterm = table.Column<string>(type: "text", nullable: true),
                cargo_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                cargo_description = table.Column<string>(type: "text", nullable: false),
                hs_code = table.Column<string>(type: "text", nullable: true),
                packages = table.Column<int>(type: "integer", nullable: false),
                gross_kg = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                cbm = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                chargeable_qty = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                containers = table.Column<int>(type: "integer", nullable: false),
                container_type = table.Column<string>(type: "text", nullable: true),
                cargo_value = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                is_dangerous = table.Column<bool>(type: "boolean", nullable: false),
                un_number = table.Column<string>(type: "text", nullable: true),
                temperature = table.Column<string>(type: "text", nullable: true),
                sales_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                quotation_id = table.Column<Guid>(type: "uuid", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                cancel_reason = table.Column<string>(type: "text", nullable: true),
                from_customer_app = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_orders", x => x.id);
                table.ForeignKey(
                    name: "fk_orders_locations_destination_id",
                    column: x => x.destination_id,
                    principalSchema: "catalog",
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_orders_locations_origin_id",
                    column: x => x.origin_id,
                    principalSchema: "catalog",
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_orders_partners_customer_id",
                    column: x => x.customer_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "quotations",
            schema: "sales",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: false),
                customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                mode = table.Column<int>(type: "integer", nullable: false),
                direction = table.Column<int>(type: "integer", nullable: false),
                origin_id = table.Column<Guid>(type: "uuid", nullable: true),
                destination_id = table.Column<Guid>(type: "uuid", nullable: true),
                incoterm = table.Column<string>(type: "text", nullable: true),
                cargo_description = table.Column<string>(type: "text", nullable: false),
                packages = table.Column<int>(type: "integer", nullable: false),
                gross_kg = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                cbm = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                containers = table.Column<int>(type: "integer", nullable: false),
                container_type = table.Column<string>(type: "text", nullable: true),
                chargeable_qty = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                valid_until = table.Column<DateOnly>(type: "date", nullable: false),
                transit_days = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                terms = table.Column<string>(type: "text", nullable: true),
                reject_reason = table.Column<string>(type: "text", nullable: true),
                total_vnd = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: true),
                sales_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_quotations", x => x.id);
                table.ForeignKey(
                    name: "fk_quotations_locations_destination_id",
                    column: x => x.destination_id,
                    principalSchema: "catalog",
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_quotations_locations_origin_id",
                    column: x => x.origin_id,
                    principalSchema: "catalog",
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_quotations_partners_customer_id",
                    column: x => x.customer_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "rate_cards",
            schema: "sales",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                side = table.Column<int>(type: "integer", nullable: false),
                partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                mode = table.Column<int>(type: "integer", nullable: false),
                origin_zone = table.Column<string>(type: "text", nullable: false),
                destination_zone = table.Column<string>(type: "text", nullable: false),
                equipment_type = table.Column<string>(type: "text", nullable: true),
                charge_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                basis = table.Column<int>(type: "integer", nullable: false),
                from_qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                price = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                min_charge = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rate_cards", x => x.id);
                table.ForeignKey(
                    name: "fk_rate_cards_items_charge_code_id",
                    column: x => x.charge_code_id,
                    principalSchema: "catalog",
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_rate_cards_partners_partner_id",
                    column: x => x.partner_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "shipments",
            schema: "forwarding",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: false),
                mode = table.Column<int>(type: "integer", nullable: false),
                direction = table.Column<int>(type: "integer", nullable: false),
                carrier_id = table.Column<Guid>(type: "uuid", nullable: true),
                agent_id = table.Column<Guid>(type: "uuid", nullable: true),
                booking_no = table.Column<string>(type: "text", nullable: true),
                master_no = table.Column<string>(type: "text", nullable: true),
                vessel_flight = table.Column<string>(type: "text", nullable: true),
                voyage = table.Column<string>(type: "text", nullable: true),
                origin_port_id = table.Column<Guid>(type: "uuid", nullable: true),
                dest_port_id = table.Column<Guid>(type: "uuid", nullable: true),
                etd = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                eta = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                atd = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ata = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                cut_off = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                doc_cut_off = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                note = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_shipments", x => x.id);
                table.ForeignKey(
                    name: "fk_shipments_locations_dest_port_id",
                    column: x => x.dest_port_id,
                    principalSchema: "catalog",
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shipments_locations_origin_port_id",
                    column: x => x.origin_port_id,
                    principalSchema: "catalog",
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shipments_partners_agent_id",
                    column: x => x.agent_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shipments_partners_carrier_id",
                    column: x => x.carrier_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "statements",
            schema: "finance",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                due_date = table.Column<DateOnly>(type: "date", nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                vat = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                total = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                paid = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                payment_ref = table.Column<string>(type: "text", nullable: false),
                external_invoice_no = table.Column<string>(type: "text", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_statements", x => x.id);
                table.ForeignKey(
                    name: "fk_statements_partners_partner_id",
                    column: x => x.partner_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "users",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                password_hash = table.Column<string>(type: "text", nullable: false),
                employee_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                department_id = table.Column<Guid>(type: "uuid", nullable: true),
                position_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                must_change_password = table.Column<bool>(type: "boolean", nullable: false),
                last_login_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                failed_login_count = table.Column<int>(type: "integer", nullable: false),
                locked_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                security_stamp = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
                table.ForeignKey(
                    name: "fk_users_department_department_id",
                    column: x => x.department_id,
                    principalSchema: "catalog",
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_users_partner_partner_id",
                    column: x => x.partner_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_users_position_position_id",
                    column: x => x.position_id,
                    principalSchema: "catalog",
                    principalTable: "positions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "drivers",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                phone = table.Column<string>(type: "text", nullable: false),
                license_no = table.Column<string>(type: "text", nullable: true),
                license_class = table.Column<string>(type: "text", nullable: true),
                license_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                health_check_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                default_vehicle_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                note = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_drivers", x => x.id);
                table.ForeignKey(
                    name: "fk_drivers_vehicles_default_vehicle_id",
                    column: x => x.default_vehicle_id,
                    principalSchema: "fleet",
                    principalTable: "vehicles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "maintenances",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                content = table.Column<string>(type: "text", nullable: false),
                garage = table.Column<string>(type: "text", nullable: true),
                cost = table.Column<decimal>(type: "numeric(14,0)", precision: 14, scale: 0, nullable: false),
                odometer_km = table.Column<int>(type: "integer", nullable: true),
                next_date = table.Column<DateOnly>(type: "date", nullable: true),
                next_km = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_maintenances", x => x.id);
                table.ForeignKey(
                    name: "fk_maintenances_vehicles_vehicle_id",
                    column: x => x.vehicle_id,
                    principalSchema: "fleet",
                    principalTable: "vehicles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "cargo_lines",
            schema: "sales",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                description = table.Column<string>(type: "text", nullable: false),
                package_type = table.Column<string>(type: "text", nullable: true),
                packages = table.Column<int>(type: "integer", nullable: false),
                length_cm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                width_cm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                height_cm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                gross_kg = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_cargo_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_cargo_lines_orders_order_id",
                    column: x => x.order_id,
                    principalSchema: "sales",
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "order_milestones",
            schema: "sales",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<int>(type: "integer", nullable: false),
                at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                place = table.Column<string>(type: "text", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                is_public = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_order_milestones", x => x.id);
                table.ForeignKey(
                    name: "fk_order_milestones_orders_order_id",
                    column: x => x.order_id,
                    principalSchema: "sales",
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "quotation_lines",
            schema: "sales",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                quotation_id = table.Column<Guid>(type: "uuid", nullable: false),
                charge_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                description = table.Column<string>(type: "text", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                unit = table.Column<string>(type: "text", nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                currency = table.Column<string>(type: "text", nullable: false),
                exchange_rate = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                vat_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_quotation_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_quotation_lines_quotations_quotation_id",
                    column: x => x.quotation_id,
                    principalSchema: "sales",
                    principalTable: "quotations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "containers",
            schema: "forwarding",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                type = table.Column<string>(type: "text", nullable: false),
                seal_no = table.Column<string>(type: "text", nullable: true),
                vgm_kg = table.Column<decimal>(type: "numeric(10,1)", precision: 10, scale: 1, nullable: true),
                free_dem_days = table.Column<int>(type: "integer", nullable: false),
                free_det_days = table.Column<int>(type: "integer", nullable: false),
                gate_out = table.Column<DateOnly>(type: "date", nullable: true),
                empty_return = table.Column<DateOnly>(type: "date", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_containers", x => x.id);
                table.ForeignKey(
                    name: "fk_containers_shipments_shipment_id",
                    column: x => x.shipment_id,
                    principalSchema: "forwarding",
                    principalTable: "shipments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "customs_declarations",
            schema: "forwarding",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                type_code = table.Column<string>(type: "text", nullable: true),
                customs_office = table.Column<string>(type: "text", nullable: true),
                declared_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                channel = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                cleared_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                import_duty = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                vat_amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_customs_declarations", x => x.id);
                table.ForeignKey(
                    name: "fk_customs_declarations_orders_order_id",
                    column: x => x.order_id,
                    principalSchema: "sales",
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_customs_declarations_shipments_shipment_id",
                    column: x => x.shipment_id,
                    principalSchema: "forwarding",
                    principalTable: "shipments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "documents",
            schema: "forwarding",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                doc_no = table.Column<string>(type: "text", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                required = table.Column<bool>(type: "boolean", nullable: false),
                shared = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_documents", x => x.id);
                table.ForeignKey(
                    name: "fk_documents_shipments_shipment_id",
                    column: x => x.shipment_id,
                    principalSchema: "forwarding",
                    principalTable: "shipments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "shipment_orders",
            schema: "forwarding",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                house_no = table.Column<string>(type: "text", nullable: true),
                freight = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_shipment_orders", x => x.id);
                table.ForeignKey(
                    name: "fk_shipment_orders_orders_order_id",
                    column: x => x.order_id,
                    principalSchema: "sales",
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shipment_orders_shipments_shipment_id",
                    column: x => x.shipment_id,
                    principalSchema: "forwarding",
                    principalTable: "shipments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "payments",
            schema: "finance",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                statement_id = table.Column<Guid>(type: "uuid", nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                method = table.Column<int>(type: "integer", nullable: false),
                paid_on = table.Column<DateOnly>(type: "date", nullable: false),
                reference = table.Column<string>(type: "text", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                reported_by_customer = table.Column<bool>(type: "boolean", nullable: false),
                confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                reject_reason = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payments", x => x.id);
                table.ForeignKey(
                    name: "fk_payments_statements_statement_id",
                    column: x => x.statement_id,
                    principalSchema: "finance",
                    principalTable: "statements",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_roles",
            schema: "core",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_roles", x => new { x.user_id, x.role_id });
                table.ForeignKey(
                    name: "fk_user_roles_roles_role_id",
                    column: x => x.role_id,
                    principalSchema: "core",
                    principalTable: "roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_user_roles_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "trips",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: false),
                vehicle_id = table.Column<Guid>(type: "uuid", nullable: true),
                driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                carrier_id = table.Column<Guid>(type: "uuid", nullable: true),
                external_plate = table.Column<string>(type: "text", nullable: true),
                external_driver = table.Column<string>(type: "text", nullable: true),
                external_phone = table.Column<string>(type: "text", nullable: true),
                hire_cost = table.Column<decimal>(type: "numeric(16,0)", precision: 16, scale: 0, nullable: false),
                planned_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                planned_end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                start_odometer = table.Column<int>(type: "integer", nullable: true),
                end_odometer = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                last_lat = table.Column<double>(type: "double precision", nullable: true),
                last_lng = table.Column<double>(type: "double precision", nullable: true),
                last_position_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                cancel_reason = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_trips", x => x.id);
                table.ForeignKey(
                    name: "fk_trips_drivers_driver_id",
                    column: x => x.driver_id,
                    principalSchema: "fleet",
                    principalTable: "drivers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_trips_partners_carrier_id",
                    column: x => x.carrier_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_trips_vehicles_vehicle_id",
                    column: x => x.vehicle_id,
                    principalSchema: "fleet",
                    principalTable: "vehicles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "charges",
            schema: "finance",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                side = table.Column<int>(type: "integer", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: true),
                shipment_id = table.Column<Guid>(type: "uuid", nullable: true),
                trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                charge_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                description = table.Column<string>(type: "text", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                exchange_rate = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                vat_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                amount_vnd = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                vat_vnd = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                statement_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_charges", x => x.id);
                table.ForeignKey(
                    name: "fk_charges_orders_order_id",
                    column: x => x.order_id,
                    principalSchema: "sales",
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_charges_partners_partner_id",
                    column: x => x.partner_id,
                    principalSchema: "catalog",
                    principalTable: "partners",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_charges_shipments_shipment_id",
                    column: x => x.shipment_id,
                    principalSchema: "forwarding",
                    principalTable: "shipments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_charges_statements_statement_id",
                    column: x => x.statement_id,
                    principalSchema: "finance",
                    principalTable: "statements",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_charges_trips_trip_id",
                    column: x => x.trip_id,
                    principalSchema: "fleet",
                    principalTable: "trips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "driver_expenses",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                type_id = table.Column<Guid>(type: "uuid", nullable: true),
                amount = table.Column<decimal>(type: "numeric(14,0)", precision: 14, scale: 0, nullable: false),
                at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                note = table.Column<string>(type: "text", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                reject_reason = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_driver_expenses", x => x.id);
                table.ForeignKey(
                    name: "fk_driver_expenses_items_type_id",
                    column: x => x.type_id,
                    principalSchema: "catalog",
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_driver_expenses_trips_trip_id",
                    column: x => x.trip_id,
                    principalSchema: "fleet",
                    principalTable: "trips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "fuel_logs",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                liters = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                amount = table.Column<decimal>(type: "numeric(14,0)", precision: 14, scale: 0, nullable: false),
                odometer_km = table.Column<int>(type: "integer", nullable: false),
                station = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fuel_logs", x => x.id);
                table.ForeignKey(
                    name: "fk_fuel_logs_trips_trip_id",
                    column: x => x.trip_id,
                    principalSchema: "fleet",
                    principalTable: "trips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_fuel_logs_vehicles_vehicle_id",
                    column: x => x.vehicle_id,
                    principalSchema: "fleet",
                    principalTable: "vehicles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "trip_stops",
            schema: "fleet",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                seq = table.Column<int>(type: "integer", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                is_final = table.Column<bool>(type: "boolean", nullable: false),
                place = table.Column<string>(type: "text", nullable: false),
                contact = table.Column<string>(type: "text", nullable: true),
                phone = table.Column<string>(type: "text", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                arrived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                done_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                receiver_name = table.Column<string>(type: "text", nullable: true),
                fail_reason = table.Column<string>(type: "text", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                lat = table.Column<double>(type: "double precision", nullable: true),
                lng = table.Column<double>(type: "double precision", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_trip_stops", x => x.id);
                table.ForeignKey(
                    name: "fk_trip_stops_orders_order_id",
                    column: x => x.order_id,
                    principalSchema: "sales",
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_trip_stops_trips_trip_id",
                    column: x => x.trip_id,
                    principalSchema: "fleet",
                    principalTable: "trips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_owner_type_owner_id",
            schema: "core",
            table: "attachments",
            columns: new[] { "owner_type", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_log_at",
            schema: "core",
            table: "audit_log",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_audit_log_entity_type_entity_id",
            schema: "core",
            table: "audit_log",
            columns: new[] { "entity_type", "entity_id" });

        migrationBuilder.CreateIndex(
            name: "ix_cargo_lines_order_id",
            schema: "sales",
            table: "cargo_lines",
            column: "order_id");

        migrationBuilder.CreateIndex(
            name: "ix_charges_order_id",
            schema: "finance",
            table: "charges",
            column: "order_id");

        migrationBuilder.CreateIndex(
            name: "ix_charges_partner_id_side_statement_id",
            schema: "finance",
            table: "charges",
            columns: new[] { "partner_id", "side", "statement_id" });

        migrationBuilder.CreateIndex(
            name: "ix_charges_shipment_id",
            schema: "finance",
            table: "charges",
            column: "shipment_id");

        migrationBuilder.CreateIndex(
            name: "ix_charges_statement_id",
            schema: "finance",
            table: "charges",
            column: "statement_id");

        migrationBuilder.CreateIndex(
            name: "ix_charges_trip_id",
            schema: "finance",
            table: "charges",
            column: "trip_id");

        migrationBuilder.CreateIndex(
            name: "ix_containers_shipment_id_number",
            schema: "forwarding",
            table: "containers",
            columns: new[] { "shipment_id", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_customs_declarations_number",
            schema: "forwarding",
            table: "customs_declarations",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_customs_declarations_order_id",
            schema: "forwarding",
            table: "customs_declarations",
            column: "order_id");

        migrationBuilder.CreateIndex(
            name: "ix_customs_declarations_shipment_id",
            schema: "forwarding",
            table: "customs_declarations",
            column: "shipment_id");

        migrationBuilder.CreateIndex(
            name: "ix_departments_code",
            schema: "catalog",
            table: "departments",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_departments_parent_id",
            schema: "catalog",
            table: "departments",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_shipment_id",
            schema: "forwarding",
            table: "documents",
            column: "shipment_id");

        migrationBuilder.CreateIndex(
            name: "ix_driver_expenses_status",
            schema: "fleet",
            table: "driver_expenses",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_driver_expenses_trip_id",
            schema: "fleet",
            table: "driver_expenses",
            column: "trip_id");

        migrationBuilder.CreateIndex(
            name: "ix_driver_expenses_type_id",
            schema: "fleet",
            table: "driver_expenses",
            column: "type_id");

        migrationBuilder.CreateIndex(
            name: "ix_drivers_code",
            schema: "fleet",
            table: "drivers",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_drivers_default_vehicle_id",
            schema: "fleet",
            table: "drivers",
            column: "default_vehicle_id");

        migrationBuilder.CreateIndex(
            name: "ix_exchange_rates_currency_date",
            schema: "catalog",
            table: "exchange_rates",
            columns: new[] { "currency", "date" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_fuel_logs_trip_id",
            schema: "fleet",
            table: "fuel_logs",
            column: "trip_id");

        migrationBuilder.CreateIndex(
            name: "ix_fuel_logs_vehicle_id_odometer_km",
            schema: "fleet",
            table: "fuel_logs",
            columns: new[] { "vehicle_id", "odometer_km" });

        migrationBuilder.CreateIndex(
            name: "ix_items_category_code",
            schema: "catalog",
            table: "items",
            columns: new[] { "category", "code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_locations_code",
            schema: "catalog",
            table: "locations",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_locations_zone",
            schema: "catalog",
            table: "locations",
            column: "zone");

        migrationBuilder.CreateIndex(
            name: "ix_maintenances_vehicle_id_date",
            schema: "fleet",
            table: "maintenances",
            columns: new[] { "vehicle_id", "date" });

        migrationBuilder.CreateIndex(
            name: "ix_notifications_user_id_dedup_key",
            schema: "core",
            table: "notifications",
            columns: new[] { "user_id", "dedup_key" },
            unique: true,
            filter: "dedup_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_user_id_read_at_created_at",
            schema: "core",
            table: "notifications",
            columns: new[] { "user_id", "read_at", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_order_milestones_order_id_at",
            schema: "sales",
            table: "order_milestones",
            columns: new[] { "order_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_orders_code",
            schema: "sales",
            table: "orders",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_orders_customer_id_created_at",
            schema: "sales",
            table: "orders",
            columns: new[] { "customer_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_orders_destination_id",
            schema: "sales",
            table: "orders",
            column: "destination_id");

        migrationBuilder.CreateIndex(
            name: "ix_orders_origin_id",
            schema: "sales",
            table: "orders",
            column: "origin_id");

        migrationBuilder.CreateIndex(
            name: "ix_orders_status_mode",
            schema: "sales",
            table: "orders",
            columns: new[] { "status", "mode" });

        migrationBuilder.CreateIndex(
            name: "ix_orders_tracking_code",
            schema: "sales",
            table: "orders",
            column: "tracking_code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_partners_code",
            schema: "catalog",
            table: "partners",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_partners_tax_code",
            schema: "catalog",
            table: "partners",
            column: "tax_code");

        migrationBuilder.CreateIndex(
            name: "ix_payments_statement_id",
            schema: "finance",
            table: "payments",
            column: "statement_id");

        migrationBuilder.CreateIndex(
            name: "ix_payments_status",
            schema: "finance",
            table: "payments",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_positions_code",
            schema: "catalog",
            table: "positions",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_quotation_lines_quotation_id",
            schema: "sales",
            table: "quotation_lines",
            column: "quotation_id");

        migrationBuilder.CreateIndex(
            name: "ix_quotations_code",
            schema: "sales",
            table: "quotations",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_quotations_customer_id_status",
            schema: "sales",
            table: "quotations",
            columns: new[] { "customer_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_quotations_destination_id",
            schema: "sales",
            table: "quotations",
            column: "destination_id");

        migrationBuilder.CreateIndex(
            name: "ix_quotations_origin_id",
            schema: "sales",
            table: "quotations",
            column: "origin_id");

        migrationBuilder.CreateIndex(
            name: "ix_rate_cards_charge_code_id",
            schema: "sales",
            table: "rate_cards",
            column: "charge_code_id");

        migrationBuilder.CreateIndex(
            name: "ix_rate_cards_partner_id",
            schema: "sales",
            table: "rate_cards",
            column: "partner_id");

        migrationBuilder.CreateIndex(
            name: "ix_rate_cards_side_mode_origin_zone_destination_zone",
            schema: "sales",
            table: "rate_cards",
            columns: new[] { "side", "mode", "origin_zone", "destination_zone" });

        migrationBuilder.CreateIndex(
            name: "ix_roles_code",
            schema: "core",
            table: "roles",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_shipment_orders_order_id",
            schema: "forwarding",
            table: "shipment_orders",
            column: "order_id");

        migrationBuilder.CreateIndex(
            name: "ix_shipment_orders_shipment_id_order_id",
            schema: "forwarding",
            table: "shipment_orders",
            columns: new[] { "shipment_id", "order_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_shipments_agent_id",
            schema: "forwarding",
            table: "shipments",
            column: "agent_id");

        migrationBuilder.CreateIndex(
            name: "ix_shipments_carrier_id",
            schema: "forwarding",
            table: "shipments",
            column: "carrier_id");

        migrationBuilder.CreateIndex(
            name: "ix_shipments_code",
            schema: "forwarding",
            table: "shipments",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_shipments_dest_port_id",
            schema: "forwarding",
            table: "shipments",
            column: "dest_port_id");

        migrationBuilder.CreateIndex(
            name: "ix_shipments_master_no",
            schema: "forwarding",
            table: "shipments",
            column: "master_no");

        migrationBuilder.CreateIndex(
            name: "ix_shipments_origin_port_id",
            schema: "forwarding",
            table: "shipments",
            column: "origin_port_id");

        migrationBuilder.CreateIndex(
            name: "ix_shipments_status_etd",
            schema: "forwarding",
            table: "shipments",
            columns: new[] { "status", "etd" });

        migrationBuilder.CreateIndex(
            name: "ix_statements_code",
            schema: "finance",
            table: "statements",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_statements_kind_status_due_date",
            schema: "finance",
            table: "statements",
            columns: new[] { "kind", "status", "due_date" });

        migrationBuilder.CreateIndex(
            name: "ix_statements_partner_id_status",
            schema: "finance",
            table: "statements",
            columns: new[] { "partner_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_statements_payment_ref",
            schema: "finance",
            table: "statements",
            column: "payment_ref",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_trip_stops_order_id",
            schema: "fleet",
            table: "trip_stops",
            column: "order_id");

        migrationBuilder.CreateIndex(
            name: "ix_trip_stops_trip_id_seq",
            schema: "fleet",
            table: "trip_stops",
            columns: new[] { "trip_id", "seq" });

        migrationBuilder.CreateIndex(
            name: "ix_trips_carrier_id",
            schema: "fleet",
            table: "trips",
            column: "carrier_id");

        migrationBuilder.CreateIndex(
            name: "ix_trips_code",
            schema: "fleet",
            table: "trips",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_trips_driver_id",
            schema: "fleet",
            table: "trips",
            column: "driver_id");

        migrationBuilder.CreateIndex(
            name: "ix_trips_status_planned_start",
            schema: "fleet",
            table: "trips",
            columns: new[] { "status", "planned_start" });

        migrationBuilder.CreateIndex(
            name: "ix_trips_vehicle_id",
            schema: "fleet",
            table: "trips",
            column: "vehicle_id");

        migrationBuilder.CreateIndex(
            name: "ix_user_roles_role_id",
            schema: "core",
            table: "user_roles",
            column: "role_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_department_id",
            schema: "core",
            table: "users",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_driver_id",
            schema: "core",
            table: "users",
            column: "driver_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            schema: "core",
            table: "users",
            column: "email");

        migrationBuilder.CreateIndex(
            name: "ix_users_partner_id",
            schema: "core",
            table: "users",
            column: "partner_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_position_id",
            schema: "core",
            table: "users",
            column: "position_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_user_name",
            schema: "core",
            table: "users",
            column: "user_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_vehicles_plate",
            schema: "fleet",
            table: "vehicles",
            column: "plate",
            unique: true);
        // Chặn trùng lịch xe, tài xế ở mức database
            migrationBuilder.Sql(TransportManager.Modules.Fleet.FleetModel.ExclusionSql);
        }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "attachments",
            schema: "core");

        migrationBuilder.DropTable(
            name: "audit_log",
            schema: "core");

        migrationBuilder.DropTable(
            name: "cargo_lines",
            schema: "sales");

        migrationBuilder.DropTable(
            name: "charges",
            schema: "finance");

        migrationBuilder.DropTable(
            name: "containers",
            schema: "forwarding");

        migrationBuilder.DropTable(
            name: "customs_declarations",
            schema: "forwarding");

        migrationBuilder.DropTable(
            name: "documents",
            schema: "forwarding");

        migrationBuilder.DropTable(
            name: "driver_expenses",
            schema: "fleet");

        migrationBuilder.DropTable(
            name: "exchange_rates",
            schema: "catalog");

        migrationBuilder.DropTable(
            name: "fuel_logs",
            schema: "fleet");

        migrationBuilder.DropTable(
            name: "maintenances",
            schema: "fleet");

        migrationBuilder.DropTable(
            name: "notifications",
            schema: "core");

        migrationBuilder.DropTable(
            name: "number_sequences",
            schema: "core");

        migrationBuilder.DropTable(
            name: "order_milestones",
            schema: "sales");

        migrationBuilder.DropTable(
            name: "payments",
            schema: "finance");

        migrationBuilder.DropTable(
            name: "quotation_lines",
            schema: "sales");

        migrationBuilder.DropTable(
            name: "rate_cards",
            schema: "sales");

        migrationBuilder.DropTable(
            name: "settings",
            schema: "core");

        migrationBuilder.DropTable(
            name: "shipment_orders",
            schema: "forwarding");

        migrationBuilder.DropTable(
            name: "trip_stops",
            schema: "fleet");

        migrationBuilder.DropTable(
            name: "user_roles",
            schema: "core");

        migrationBuilder.DropTable(
            name: "statements",
            schema: "finance");

        migrationBuilder.DropTable(
            name: "quotations",
            schema: "sales");

        migrationBuilder.DropTable(
            name: "items",
            schema: "catalog");

        migrationBuilder.DropTable(
            name: "shipments",
            schema: "forwarding");

        migrationBuilder.DropTable(
            name: "orders",
            schema: "sales");

        migrationBuilder.DropTable(
            name: "trips",
            schema: "fleet");

        migrationBuilder.DropTable(
            name: "roles",
            schema: "core");

        migrationBuilder.DropTable(
            name: "users",
            schema: "core");

        migrationBuilder.DropTable(
            name: "locations",
            schema: "catalog");

        migrationBuilder.DropTable(
            name: "drivers",
            schema: "fleet");

        migrationBuilder.DropTable(
            name: "departments",
            schema: "catalog");

        migrationBuilder.DropTable(
            name: "partners",
            schema: "catalog");

        migrationBuilder.DropTable(
            name: "positions",
            schema: "catalog");

        migrationBuilder.DropTable(
            name: "vehicles",
            schema: "fleet");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:btree_gist", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");
    }
}
