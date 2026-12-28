using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeatherLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "weather_latitude",
                table: "signage_settings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "weather_location_name",
                table: "signage_settings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "weather_longitude",
                table: "signage_settings",
                type: "double precision",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "signage_settings",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000001"),
                columns: new[] { "weather_latitude", "weather_location_name", "weather_longitude" },
                values: new object[] { null, null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "weather_latitude",
                table: "signage_settings");

            migrationBuilder.DropColumn(
                name: "weather_location_name",
                table: "signage_settings");

            migrationBuilder.DropColumn(
                name: "weather_longitude",
                table: "signage_settings");
        }
    }
}
