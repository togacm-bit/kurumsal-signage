using KurumsalSignage.Infrastructure.Persistence;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
[Collection(IdentityCollection.Name)]
public sealed class WeatherLocationMigrationTests : IAsyncLifetime
{
    private const string BeforeMigration = "20261222104658_AddTrainingPresentation";
    private const string TargetMigration = "20261228055431_AddWeatherLocation";

    private readonly PostgresFixture _postgres;
    private string _connectionString = string.Empty;

    public WeatherLocationMigrationTests(PostgresFixture postgres) => _postgres = postgres;

    public async Task InitializeAsync() => _connectionString = await _postgres.CreateDatabaseAsync();

    public async Task DisposeAsync() => await _postgres.DropDatabaseAsync(_connectionString);

    [Fact]
    public async Task Migration_PreservesExistingWeatherDetailsAndLeavesLocationNull()
    {
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(BeforeMigration);
        }

        await using (var connection = new NpgsqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            await using var update = new NpgsqlCommand(
                """
                UPDATE signage_settings
                SET weather_details = 'feels-like,humidity',
                    info_text = 'Mevcut bilgi metni'
                WHERE id = '00000000-0000-0000-0000-000000000001';
                """,
                connection);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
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
                SELECT weather_details, info_text, weather_location_name, weather_latitude, weather_longitude
                FROM signage_settings
                WHERE id = '00000000-0000-0000-0000-000000000001';
                """,
                connection);
            await using var reader = await query.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("feels-like,humidity", reader.GetString(0));
            Assert.Equal("Mevcut bilgi metni", reader.GetString(1));
            Assert.True(reader.IsDBNull(2));
            Assert.True(reader.IsDBNull(3));
            Assert.True(reader.IsDBNull(4));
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
