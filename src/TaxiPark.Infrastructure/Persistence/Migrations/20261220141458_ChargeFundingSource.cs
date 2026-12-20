using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxiPark.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChargeFundingSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "funding_source",
                table: "charges",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("UPDATE charges SET funding_source = 2 WHERE type IN ('DriverLateCancelFine', 'DriverNoShowFine', 'DriverAbortFine');");
            migrationBuilder.Sql("""
                UPDATE charges
                SET funding_source = 1
                WHERE type = 'CustomerWaitFee'
                  AND EXISTS (
                      SELECT 1 FROM payments
                      WHERE payments.order_id = charges.order_id
                        AND payments.purpose = 'WaitFee'
                        AND payments.status IN ('Settled', 'PartiallyRefunded', 'Refunded')
                        AND payments.amount = charges.amount);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "funding_source",
                table: "charges");
        }
    }
}
