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

            // B-17: kirlenmiş bir veritabanında birden çok aktif oturum (ended_at_utc IS NULL)
            // varsa NULLS NOT DISTINCT indeksi 23505 ile patlar ve uygulama açılmaz. En eski
            // başlangıçlı aktif oturum korunur, diğerleri migration anında kapatılır.
            migrationBuilder.Sql(
                """
                WITH keeper AS (
                    SELECT id
                    FROM training_sessions
                    WHERE ended_at_utc IS NULL
                    ORDER BY started_at_utc, id
                    LIMIT 1
                )
                UPDATE training_sessions
                SET ended_at_utc = NOW()
                WHERE ended_at_utc IS NULL
                  AND id <> (SELECT id FROM keeper);
                """);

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
