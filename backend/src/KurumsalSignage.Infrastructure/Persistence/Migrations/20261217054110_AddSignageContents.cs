using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSignageContents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "signage_contents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    duration_seconds = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    media_file_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    media_content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    media_size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_signage_contents", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_signage_contents_sort_order",
                table: "signage_contents",
                column: "sort_order",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "signage_contents");
        }
    }
}
