using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Domain.Training;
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

    public DbSet<TrainingSession> TrainingSessions => Set<TrainingSession>();

    public DbSet<TrainingParticipation> TrainingParticipations => Set<TrainingParticipation>();

    public DbSet<QuizQuestion> QuizQuestions => Set<QuizQuestion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new UserSessionConfiguration());
        modelBuilder.ApplyConfiguration(new AccidentRecordConfiguration());
        modelBuilder.ApplyConfiguration(new SignageSettingsConfiguration());
        modelBuilder.ApplyConfiguration(new SignageContentConfiguration());
        modelBuilder.ApplyConfiguration(new SignageAlertConfiguration());
        modelBuilder.ApplyConfiguration(new TrainingSessionConfiguration());
        modelBuilder.ApplyConfiguration(new TrainingParticipationConfiguration());
        modelBuilder.ApplyConfiguration(new QuizQuestionConfiguration());
    }
}
