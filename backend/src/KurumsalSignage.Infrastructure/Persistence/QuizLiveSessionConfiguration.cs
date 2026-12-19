using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class QuizLiveSessionConfiguration : IEntityTypeConfiguration<QuizLiveSession>
{
    public void Configure(EntityTypeBuilder<QuizLiveSession> builder)
    {
        builder.ToTable("quiz_live_sessions");

        builder.HasKey(session => session.Id).HasName("pk_quiz_live_sessions");
        builder.Property(session => session.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(session => session.StartedAtUtc).HasColumnName("started_at_utc").IsRequired();
        builder.Property(session => session.EndedAtUtc).HasColumnName("ended_at_utc");

        // Aynı anda en fazla bir aktif sınav (R-1): NULLS NOT DISTINCT (B-16 dersi).
        builder.HasIndex(session => session.EndedAtUtc)
            .IsUnique()
            .HasFilter("ended_at_utc IS NULL")
            .AreNullsDistinct(false)
            .HasDatabaseName("ux_quiz_live_sessions_single_active");

        builder.OwnsMany(session => session.Questions, questions =>
        {
            questions.ToTable("quiz_live_questions");
            questions.WithOwner().HasForeignKey(question => question.SessionId)
                .HasConstraintName("fk_quiz_live_questions_sessions");
            questions.HasKey(question => question.Id).HasName("pk_quiz_live_questions");
            questions.Property(question => question.Id).HasColumnName("id").ValueGeneratedNever();
            questions.Property(question => question.SessionId).HasColumnName("session_id").ValueGeneratedNever();
            questions.Property(question => question.Order).HasColumnName("order").IsRequired();
            questions.Property(question => question.Text).HasColumnName("text")
                .HasMaxLength(QuizQuestion.TextMaxLength)
                .IsRequired();
            questions.Property(question => question.CorrectOptionIndex).HasColumnName("correct_option_index").IsRequired();
            questions.Property(question => question.DurationSeconds).HasColumnName("duration_seconds").IsRequired();
            questions.Property(question => question.OpenedAtUtc).HasColumnName("opened_at_utc");
            questions.Property(question => question.ClosedAtUtc).HasColumnName("closed_at_utc");
            questions.HasIndex(question => new { question.SessionId, question.Order })
                .IsUnique()
                .HasDatabaseName("ux_quiz_live_questions_session_order");

            questions.OwnsMany(question => question.Options, options =>
            {
                options.ToTable("quiz_live_question_options");
                options.WithOwner().HasForeignKey(option => option.QuestionId)
                    .HasConstraintName("fk_quiz_live_question_options_questions");
                options.HasKey(option => new { option.QuestionId, option.OptionIndex })
                    .HasName("pk_quiz_live_question_options");
                options.Property(option => option.QuestionId).HasColumnName("question_id").ValueGeneratedNever();
                options.Property(option => option.OptionIndex).HasColumnName("option_index").ValueGeneratedNever();
                options.Property(option => option.Text).HasColumnName("text")
                    .HasMaxLength(QuizQuestion.OptionMaxLength)
                    .IsRequired();
            });
        });
    }
}

public sealed class QuizLiveParticipationConfiguration : IEntityTypeConfiguration<QuizLiveParticipation>
{
    public void Configure(EntityTypeBuilder<QuizLiveParticipation> builder)
    {
        builder.ToTable("quiz_live_participations");

        builder.HasKey(participation => participation.Id).HasName("pk_quiz_live_participations");
        builder.Property(participation => participation.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(participation => participation.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(participation => participation.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(participation => participation.DisplayName).HasColumnName("display_name")
            .HasMaxLength(QuizLiveParticipation.DisplayNameMaxLength)
            .IsRequired();
        builder.Property(participation => participation.JoinedAtUtc).HasColumnName("joined_at_utc").IsRequired();

        builder.HasIndex(participation => new { participation.SessionId, participation.UserId })
            .IsUnique()
            .HasDatabaseName("ux_quiz_live_participations_session_user");

        builder.HasOne<QuizLiveSession>()
            .WithMany()
            .HasForeignKey(participation => participation.SessionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_quiz_live_participations_sessions");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(participation => participation.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_quiz_live_participations_users");
    }
}

public sealed class QuizLiveAnswerConfiguration : IEntityTypeConfiguration<QuizLiveAnswer>
{
    public void Configure(EntityTypeBuilder<QuizLiveAnswer> builder)
    {
        builder.ToTable("quiz_live_answers");

        builder.HasKey(answer => answer.Id).HasName("pk_quiz_live_answers");
        builder.Property(answer => answer.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(answer => answer.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(answer => answer.QuestionId).HasColumnName("question_id").IsRequired();
        builder.Property(answer => answer.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(answer => answer.SelectedOptionIndex).HasColumnName("selected_option_index").IsRequired();
        builder.Property(answer => answer.AnsweredAtUtc).HasColumnName("answered_at_utc").IsRequired();
        builder.Property(answer => answer.IsCorrect).HasColumnName("is_correct").IsRequired();

        builder.HasIndex(answer => new { answer.QuestionId, answer.UserId })
            .IsUnique()
            .HasDatabaseName("ux_quiz_live_answers_question_user");

        builder.HasOne<QuizLiveSession>()
            .WithMany()
            .HasForeignKey(answer => answer.SessionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_quiz_live_answers_sessions");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(answer => answer.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_quiz_live_answers_users");
    }
}
