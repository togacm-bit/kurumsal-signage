using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrainingActiveSessionNullsNotDistinct : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_training_sessions_single_active",
                table: "training_sessions");

            migrationBuilder.CreateIndex(
                name: "ux_training_sessions_single_active",
                table: "training_sessions",
                column: "ended_at_utc",
                unique: true,
                filter: "ended_at_utc IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_training_sessions_single_active",
                table: "training_sessions");

            migrationBuilder.CreateIndex(
                name: "ux_training_sessions_single_active",
                table: "training_sessions",
                column: "ended_at_utc",
                unique: true,
                filter: "ended_at_utc IS NULL");
        }
    }
}
