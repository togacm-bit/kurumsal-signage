using KurumsalSignage.Infrastructure.Persistence;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
[Collection(IdentityCollection.Name)]
public sealed class TrainingMediaMigrationTests : IAsyncLifetime
{
    private const string BeforeMigration = "20261228055431_AddWeatherLocation";
    private const string TargetMigration = "20261228125739_AddTrainingMedia";

    private readonly PostgresFixture _postgres;
    private string _connectionString = string.Empty;

    public TrainingMediaMigrationTests(PostgresFixture postgres) => _postgres = postgres;

    public async Task InitializeAsync() => _connectionString = await _postgres.CreateDatabaseAsync();

    public async Task DisposeAsync() => await _postgres.DropDatabaseAsync(_connectionString);

    [Fact]
    public async Task Migration_AddsClosedMediaChannelAndFloorTable_PreservingTraining()
    {
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(BeforeMigration);
        }

        var sessionId = Guid.CreateVersion7();
        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO training_sessions (id, title, description, started_at_utc, ended_at_utc, current_presentation_position)
                VALUES (@id, 'Mevcut eğitim', 'Açıklama', TIMESTAMPTZ '2026-12-28T08:00:00Z', NULL, NULL);
                INSERT INTO training_session_equipment (session_id, equipment_id) VALUES (@id, 'ppe');
                """,
                connection);
            insert.Parameters.AddWithValue("id", sessionId);
            await insert.ExecuteNonQueryAsync();
        }

        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            await using var query = new NpgsqlCommand(
                """
                SELECT title, description, media_channel_open,
                       (SELECT count(*) FROM training_session_equipment WHERE session_id = @id),
                       (SELECT count(*) FROM training_floor_participants WHERE session_id = @id),
                       (SELECT count(*) FROM training_media_cleanup_jobs)
                FROM training_sessions WHERE id = @id;
                """,
                connection);
            query.Parameters.AddWithValue("id", sessionId);
            await using var reader = await query.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("Mevcut eğitim", reader.GetString(0));
            Assert.Equal("Açıklama", reader.GetString(1));
            Assert.False(reader.GetBoolean(2));
            Assert.Equal(1L, reader.GetInt64(3));
            Assert.Equal(0L, reader.GetInt64(4));
            Assert.Equal(0L, reader.GetInt64(5));
        }

        await using (var db = CreateContext())
        {
            await db.Database.MigrateAsync();
        }
    }

    private SignageDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SignageDbContext>()
            .UseNpgsql(_connectionString)
            .Options);
}
