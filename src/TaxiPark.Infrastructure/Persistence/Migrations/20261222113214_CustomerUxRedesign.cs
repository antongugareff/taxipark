using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxiPark.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerUxRedesign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "customer_rating",
                table: "orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "estimated_duration_minutes",
                table: "orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rated_at_utc",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_rating",
                table: "orders",
                sql: "customer_rating IS NULL OR (customer_rating >= 1 AND customer_rating <= 5)");

            // At the default average speed of 60 km/h one kilometre takes one minute.
            migrationBuilder.Sql(
                "UPDATE orders SET estimated_duration_minutes = GREATEST(1, CEIL(estimated_distance_meters / 1000.0)::int) " +
                "WHERE estimated_duration_minutes = 0 AND estimated_distance_meters > 0;");

            migrationBuilder.Sql(@"
CREATE OR REPLACE VIEW driver_statistics AS
SELECT
    d.id AS driver_id,
    (SELECT COUNT(*) FROM orders o
      WHERE o.assigned_driver_id = d.id AND o.status = 'Completed') AS completed_orders_count,
    (SELECT COUNT(*) FROM orders o
      WHERE o.assigned_driver_id = d.id AND o.status = 'Cancelled'
        AND o.cancelled_by_user_id = d.user_id) AS driver_cancelled_orders_count,
    (SELECT COUNT(*) FROM orders o
      WHERE o.assigned_driver_id = d.id AND o.status = 'Completed'
        AND o.customer_rating IS NOT NULL) AS ratings_count,
    (SELECT AVG(last_ratings.customer_rating)
       FROM (
           SELECT o.customer_rating
             FROM orders o
            WHERE o.assigned_driver_id = d.id AND o.status = 'Completed'
              AND o.customer_rating IS NOT NULL
            ORDER BY o.completed_at_utc DESC
            LIMIT 100
       ) last_ratings) AS average_rating
FROM drivers d;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS driver_statistics;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_rating",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "customer_rating",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "estimated_duration_minutes",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "rated_at_utc",
                table: "orders");
        }
    }
}
