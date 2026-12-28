using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrainingMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "media_channel_open",
                table: "training_sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "training_floor_participants",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    granted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_training_floor_participants", x => new { x.session_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_training_floor_participants_sessions",
                        column: x => x.session_id,
                        principalTable: "training_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_training_floor_participants_users",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "training_media_cleanup_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    room_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    identity = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_training_media_cleanup_jobs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_training_floor_participants_user_id",
                table: "training_floor_participants",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_training_media_cleanup_jobs_created_at_utc",
                table: "training_media_cleanup_jobs",
                column: "created_at_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "training_floor_participants");

            migrationBuilder.DropTable(
                name: "training_media_cleanup_jobs");

            migrationBuilder.DropColumn(
                name: "media_channel_open",
                table: "training_sessions");
        }
    }
}
