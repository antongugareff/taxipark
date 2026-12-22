using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxiPark.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DriverStatisticsView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
        }
    }
}
