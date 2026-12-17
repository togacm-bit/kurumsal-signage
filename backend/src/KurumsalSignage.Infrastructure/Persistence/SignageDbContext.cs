using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageDbContext : DbContext
{
    public SignageDbContext(DbContextOptions<SignageDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<AccidentRecord> AccidentRecords => Set<AccidentRecord>();

    public DbSet<SignageSettings> SignageSettings => Set<SignageSettings>();

    public DbSet<SignageContent> SignageContents => Set<SignageContent>();

    public DbSet<SignageAlert> SignageAlerts => Set<SignageAlert>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new UserSessionConfiguration());
        modelBuilder.ApplyConfiguration(new AccidentRecordConfiguration());
        modelBuilder.ApplyConfiguration(new SignageSettingsConfiguration());
        modelBuilder.ApplyConfiguration(new SignageContentConfiguration());
        modelBuilder.ApplyConfiguration(new SignageAlertConfiguration());
    }
}
