using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxiPark.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DriverCarsAndRouting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "assigned_car_id",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "route_geometry_json",
                table: "orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "route_source",
                table: "orders",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "driver_id",
                table: "cars",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_assigned_car_id",
                table: "orders",
                column: "assigned_car_id");

            migrationBuilder.CreateIndex(
                name: "ix_cars_driver_id",
                table: "cars",
                column: "driver_id");

            migrationBuilder.AddForeignKey(
                name: "fk_cars_drivers_driver_id",
                table: "cars",
                column: "driver_id",
                principalTable: "drivers",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.Sql("""
                UPDATE cars c
                SET driver_id = d.id
                FROM drivers d
                WHERE d.car_id = c.id;

                UPDATE orders o
                SET assigned_car_id = t.car_id
                FROM trips t
                WHERE t.order_id = o.id AND o.assigned_car_id IS NULL;

                UPDATE cars SET is_active = FALSE WHERE model = 'Kia Rio';
                UPDATE drivers
                SET car_id = NULL, is_online = FALSE
                WHERE car_id IN (SELECT id FROM cars WHERE model = 'Kia Rio');
                """);

            migrationBuilder.AddForeignKey(
                name: "fk_orders_cars_assigned_car_id",
                table: "orders",
                column: "assigned_car_id",
                principalTable: "cars",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cars_drivers_driver_id",
                table: "cars");

            migrationBuilder.DropForeignKey(
                name: "fk_orders_cars_assigned_car_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_assigned_car_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_cars_driver_id",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "assigned_car_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "route_geometry_json",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "route_source",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "driver_id",
                table: "cars");
        }
    }
}
