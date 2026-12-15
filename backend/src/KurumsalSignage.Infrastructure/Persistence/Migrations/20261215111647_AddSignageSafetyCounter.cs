using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSignageSafetyCounter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "accident_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    recorded_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_accident_records", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "signage_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    counter_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    info_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_signage_settings", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "signage_settings",
                columns: new[] { "id", "counter_start_date", "info_text" },
                values: new object[] { new Guid("00000000-0000-0000-0000-000000000001"), null, "" });

            migrationBuilder.CreateIndex(
                name: "ix_accident_records_date",
                table: "accident_records",
                column: "date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "accident_records");

            migrationBuilder.DropTable(
                name: "signage_settings");
        }
    }
}
