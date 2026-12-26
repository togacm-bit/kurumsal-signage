using KurumsalSignage.Api.Configuration;
using KurumsalSignage.Application.Health;
using KurumsalSignage.Infrastructure.Identity;
using KurumsalSignage.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Api.Startup;

public sealed class DatabaseInitializer : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BootstrapAdminOptions _admin;
    private readonly DatabaseInitializationState _initializationState;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        IServiceScopeFactory scopeFactory,
        BootstrapAdminOptions admin,
        DatabaseInitializationState initializationState,
        ILogger<DatabaseInitializer> logger)
    {
        _scopeFactory = scopeFactory;
        _admin = admin;
        _initializationState = initializationState;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<SignageDbContext>();
                await db.Database.MigrateAsync(stoppingToken);

                var seeder = scope.ServiceProvider.GetRequiredService<IdentitySeeder>();
                await seeder.SeedAsync(
                    _admin.Username,
                    _admin.DisplayName,
                    _admin.InitialPassword,
                    stoppingToken);

                _initializationState.MarkReady();
                _logger.LogInformation("Identity database is migrated and seeded.");
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Identity database initialization failed; retrying in {DelaySeconds} s.",
                    RetryDelay.TotalSeconds);
            }

            try
            {
                await Task.Delay(RetryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
