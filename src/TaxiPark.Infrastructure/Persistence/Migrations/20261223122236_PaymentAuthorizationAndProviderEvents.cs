using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxiPark.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentAuthorizationAndProviderEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "authorized_amount",
                table: "payments",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "authorized_at_utc",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "captured_amount",
                table: "payments",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "captured_at_utc",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "voided_at_utc",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "acquiring_fee_percent",
                table: "orders",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "driver_share_percent",
                table: "orders",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 90m);

            migrationBuilder.Sql("""
                UPDATE orders
                SET driver_share_percent = 90,
                    acquiring_fee_percent = 0;

                UPDATE payments
                SET status = 'Captured',
                    authorized_amount = amount,
                    captured_amount = amount,
                    authorized_at_utc = COALESCE(completed_at_utc, created_at_utc),
                    captured_at_utc = COALESCE(completed_at_utc, created_at_utc)
                WHERE status IN ('Held', 'Settled');

                UPDATE payments
                SET authorized_amount = amount,
                    captured_amount = amount,
                    authorized_at_utc = COALESCE(authorized_at_utc, completed_at_utc, created_at_utc),
                    captured_at_utc = COALESCE(captured_at_utc, completed_at_utc, created_at_utc)
                WHERE status IN ('PartiallyRefunded', 'Refunded');
                """);

            migrationBuilder.CreateTable(
                name: "provider_events",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    provider = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    payment_provider_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    payload_json = table.Column<string>(type: "text", nullable: true),
                    received_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_provider_events", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_provider_events_payment_provider_id",
                table: "provider_events",
                column: "payment_provider_id");

            migrationBuilder.CreateIndex(
                name: "ix_provider_events_received_at_utc",
                table: "provider_events",
                column: "received_at_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "provider_events");

            migrationBuilder.DropColumn(
                name: "authorized_amount",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "authorized_at_utc",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "captured_amount",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "captured_at_utc",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "voided_at_utc",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "acquiring_fee_percent",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "driver_share_percent",
                table: "orders");
        }
    }
}
