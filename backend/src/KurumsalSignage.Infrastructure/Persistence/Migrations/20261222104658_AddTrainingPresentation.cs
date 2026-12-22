using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrainingPresentation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "current_presentation_position",
                table: "training_sessions",
                type: "integer",
                nullable: true);


            migrationBuilder.CreateTable(
                name: "training_session_presentation_items",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    source_content_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    media_file_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    media_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    media_size_bytes = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_training_session_presentation_items", x => new { x.session_id, x.position });
                    table.ForeignKey(
                        name: "fk_training_presentation_items_sessions",
                        column: x => x.session_id,
                        principalTable: "training_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "training_session_presentation_items");

            migrationBuilder.DropColumn(
                name: "current_presentation_position",
                table: "training_sessions");

        }
    }
}
