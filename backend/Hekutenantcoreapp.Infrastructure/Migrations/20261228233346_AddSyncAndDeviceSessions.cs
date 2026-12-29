using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hekutenantcoreapp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSyncAndDeviceSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ledger_periods_tenant_id",
                table: "ledger_periods");

            migrationBuilder.AddColumn<long>(
                name: "change_number",
                table: "ledger_transactions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "change_number",
                table: "ledger_periods",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "change_number",
                table: "ledger_locations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "change_number",
                table: "ledger_events",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "change_number",
                table: "ledger_categories",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "change_number",
                table: "ledger_accounts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "device_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    tenant_id = table.Column<int>(type: "integer", nullable: true),
                    device_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    previous_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_device_sessions", x => x.id);
                    table.ForeignKey(
                        name: "FK_device_sessions_AspNetUsers_user_id",
                        column: x => x.user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_device_sessions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ledger_change_counters",
                columns: table => new
                {
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledger_change_counters", x => x.tenant_id);
                    table.ForeignKey(
                        name: "FK_ledger_change_counters_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ledger_synced_changes",
                columns: table => new
                {
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    change_id = table.Column<Guid>(type: "uuid", nullable: false),
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledger_synced_changes", x => new { x.tenant_id, x.change_id });
                    table.ForeignKey(
                        name: "FK_ledger_synced_changes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // What already exists gets its numbers too, transactions last, so a phone can download it.
            // The households share the sequence here: their numbers only have to be different and in order.
            migrationBuilder.Sql("""
                CREATE TEMP SEQUENCE ledger_numbers;
                UPDATE ledger_accounts SET change_number = nextval('ledger_numbers');
                UPDATE ledger_categories SET change_number = nextval('ledger_numbers');
                UPDATE ledger_locations SET change_number = nextval('ledger_numbers');
                UPDATE ledger_events SET change_number = nextval('ledger_numbers');
                UPDATE ledger_periods SET change_number = nextval('ledger_numbers');
                UPDATE ledger_transactions SET change_number = nextval('ledger_numbers');
                INSERT INTO ledger_change_counters (tenant_id, last_number) SELECT id, last_value FROM tenants, ledger_numbers;
                DROP SEQUENCE ledger_numbers;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ledger_transactions_tenant_id_change_number",
                table: "ledger_transactions",
                columns: new[] { "tenant_id", "change_number" });

            migrationBuilder.CreateIndex(
                name: "IX_ledger_periods_tenant_id_change_number",
                table: "ledger_periods",
                columns: new[] { "tenant_id", "change_number" });

            migrationBuilder.CreateIndex(
                name: "IX_ledger_locations_tenant_id_change_number",
                table: "ledger_locations",
                columns: new[] { "tenant_id", "change_number" });

            migrationBuilder.CreateIndex(
                name: "IX_ledger_events_tenant_id_change_number",
                table: "ledger_events",
                columns: new[] { "tenant_id", "change_number" });

            migrationBuilder.CreateIndex(
                name: "IX_ledger_categories_tenant_id_change_number",
                table: "ledger_categories",
                columns: new[] { "tenant_id", "change_number" });

            migrationBuilder.CreateIndex(
                name: "IX_ledger_accounts_tenant_id_change_number",
                table: "ledger_accounts",
                columns: new[] { "tenant_id", "change_number" });

            migrationBuilder.CreateIndex(
                name: "IX_device_sessions_tenant_id",
                table: "device_sessions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_device_sessions_user_id",
                table: "device_sessions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_change_counters_tenant_id",
                table: "ledger_change_counters",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_synced_changes_tenant_id",
                table: "ledger_synced_changes",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "device_sessions");

            migrationBuilder.DropTable(
                name: "ledger_change_counters");

            migrationBuilder.DropTable(
                name: "ledger_synced_changes");

            migrationBuilder.DropIndex(
                name: "IX_ledger_transactions_tenant_id_change_number",
                table: "ledger_transactions");

            migrationBuilder.DropIndex(
                name: "IX_ledger_periods_tenant_id_change_number",
                table: "ledger_periods");

            migrationBuilder.DropIndex(
                name: "IX_ledger_locations_tenant_id_change_number",
                table: "ledger_locations");

            migrationBuilder.DropIndex(
                name: "IX_ledger_events_tenant_id_change_number",
                table: "ledger_events");

            migrationBuilder.DropIndex(
                name: "IX_ledger_categories_tenant_id_change_number",
                table: "ledger_categories");

            migrationBuilder.DropIndex(
                name: "IX_ledger_accounts_tenant_id_change_number",
                table: "ledger_accounts");

            migrationBuilder.DropColumn(
                name: "change_number",
                table: "ledger_transactions");

            migrationBuilder.DropColumn(
                name: "change_number",
                table: "ledger_periods");

            migrationBuilder.DropColumn(
                name: "change_number",
                table: "ledger_locations");

            migrationBuilder.DropColumn(
                name: "change_number",
                table: "ledger_events");

            migrationBuilder.DropColumn(
                name: "change_number",
                table: "ledger_categories");

            migrationBuilder.DropColumn(
                name: "change_number",
                table: "ledger_accounts");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_periods_tenant_id",
                table: "ledger_periods",
                column: "tenant_id");
        }
    }
}
