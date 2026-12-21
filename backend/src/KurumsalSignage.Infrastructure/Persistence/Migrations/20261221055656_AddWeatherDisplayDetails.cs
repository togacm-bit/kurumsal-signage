using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeatherDisplayDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "weather_details",
                table: "signage_settings",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                table: "signage_settings",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000001"),
                column: "weather_details",
                value: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "weather_details",
                table: "signage_settings");
        }
    }
}
