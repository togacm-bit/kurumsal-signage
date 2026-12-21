using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurumsalSignage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConsentLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "consent_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consent_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    @event = table.Column<string>(name: "event", type: "character varying(16)", maxLength: 16, nullable: false),
                    text_version = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consent_logs", x => x.id);
                    table.ForeignKey(
                        name: "fk_consent_logs_users",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_consent_logs_occurred_at_utc",
                table: "consent_logs",
                column: "occurred_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_consent_logs_user_type_time",
                table: "consent_logs",
                columns: new[] { "user_id", "consent_type", "occurred_at_utc" });

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION consent_logs_block_mutation() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'consent_logs is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_consent_logs_append_only
                    BEFORE UPDATE OR DELETE ON consent_logs
                    FOR EACH ROW
                    EXECUTE FUNCTION consent_logs_block_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_consent_logs_append_only ON consent_logs;
                DROP FUNCTION IF EXISTS consent_logs_block_mutation();
                """);

            migrationBuilder.DropTable(
                name: "consent_logs");
        }
    }
}
