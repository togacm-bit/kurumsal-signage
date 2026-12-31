using KurumsalSignage.Infrastructure.Persistence;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
[Collection(IdentityCollection.Name)]
public sealed class TrainingActiveSessionMigrationTests : IAsyncLifetime
{
    private const string BeforeMigration = "20261218092508_AddQuizQuestions";
    private const string TargetMigration = "20261218124918_AddTrainingActiveSessionNullsNotDistinct";

    private readonly PostgresFixture _postgres;
    private string _connectionString = string.Empty;

    public TrainingActiveSessionMigrationTests(PostgresFixture postgres) => _postgres = postgres;

    public async Task InitializeAsync() => _connectionString = await _postgres.CreateDatabaseAsync();

    public async Task DisposeAsync() => await _postgres.DropDatabaseAsync(_connectionString);

    [Fact]
    public async Task Migration_ClosesSupersededActiveSessionsAndKeepsSingleActiveIndex()
    {
        // B-17 yeniden üretimi: migration öncesi şemada birden çok aktif oturum kirlenmiş bir
        // veritabanını temsil eder. Düzeltme olmadan hedef migration 23505 ile patlar.
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(BeforeMigration);
        }

        // Keeper ile aynı started_at_utc'li ama daha büyük uuid'li satır tie-break kuralını
        // (ORDER BY started_at_utc, id: en küçük id kalır) sınar (B-30).
        var keeperId = Guid.Parse("018f0000-0000-7000-8000-000000000001");
        var tiebreakSupersededId = Guid.Parse("018f0000-0000-7000-8000-000000000002");
        var firstSupersededId = Guid.NewGuid();
        var secondSupersededId = Guid.NewGuid();
        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO training_sessions (id, title, started_at_utc, ended_at_utc)
                VALUES (@tiebreak, 'Eşzamanlı ikinci aktif', TIMESTAMPTZ '2026-12-18T08:00:00Z', NULL),
                       (@keeper, 'İlk aktif', TIMESTAMPTZ '2026-12-18T08:00:00Z', NULL),
                       (@first, 'İkinci aktif', TIMESTAMPTZ '2026-12-18T09:00:00Z', NULL),
                       (@second, 'Üçüncü aktif', TIMESTAMPTZ '2026-12-18T10:00:00Z', NULL);
                """,
                connection);
            command.Parameters.AddWithValue("keeper", keeperId);
            command.Parameters.AddWithValue("tiebreak", tiebreakSupersededId);
            command.Parameters.AddWithValue("first", firstSupersededId);
            command.Parameters.AddWithValue("second", secondSupersededId);
            await command.ExecuteNonQueryAsync();
        }

        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            Assert.False(await IsEndedAsync(connection, keeperId));
            Assert.True(await IsEndedAsync(connection, tiebreakSupersededId));
            Assert.True(await IsEndedAsync(connection, firstSupersededId));
            Assert.True(await IsEndedAsync(connection, secondSupersededId));

            await using var duplicate = new NpgsqlCommand(
                """
                INSERT INTO training_sessions (id, title, started_at_utc, ended_at_utc)
                VALUES (@id, 'Yeni aktif', TIMESTAMPTZ '2026-12-18T11:00:00Z', NULL);
                """,
                connection);
            duplicate.Parameters.AddWithValue("id", Guid.NewGuid());
            var exception = await Assert.ThrowsAsync<PostgresException>(
                () => duplicate.ExecuteNonQueryAsync());
            Assert.Equal("23505", exception.SqlState);
        }

        // Temizlik sonrası şema en güncel migration'a kadar sorunsuz yükselmelidir.
        await using (var db = CreateContext())
        {
            await db.Database.MigrateAsync();
        }
    }

    [Fact]
    public async Task Migration_LeavesSingleActiveSessionUntouched()
    {
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(BeforeMigration);
        }

        var activeId = Guid.NewGuid();
        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO training_sessions (id, title, started_at_utc, ended_at_utc)
                VALUES (@active, 'Tek aktif', TIMESTAMPTZ '2026-12-18T08:00:00Z', NULL);
                """,
                connection);
            command.Parameters.AddWithValue("active", activeId);
            await command.ExecuteNonQueryAsync();
        }

        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            Assert.False(await IsEndedAsync(connection, activeId));
        }
    }

    private SignageDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SignageDbContext>()
            .UseNpgsql(_connectionString)
            .Options);

    private static async Task<bool> IsEndedAsync(NpgsqlConnection connection, Guid id)
    {
        await using var command = new NpgsqlCommand(
            "SELECT ended_at_utc IS NOT NULL FROM training_sessions WHERE id = @id;",
            connection);
        command.Parameters.AddWithValue("id", id);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
}
