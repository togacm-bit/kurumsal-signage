using KurumsalSignage.Domain.Quiz;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class QuizQuestionConfiguration : IEntityTypeConfiguration<QuizQuestion>
{
    public void Configure(EntityTypeBuilder<QuizQuestion> builder)
    {
        builder.ToTable("quiz_questions");

        builder.HasKey(question => question.Id).HasName("pk_quiz_questions");
        builder.Property(question => question.Id).HasColumnName("id");
        builder.Property(question => question.Text).HasColumnName("text")
            .HasMaxLength(QuizQuestion.TextMaxLength)
            .IsRequired();
        builder.Property(question => question.CorrectOptionIndex).HasColumnName("correct_option_index").IsRequired();
        builder.Property(question => question.DurationSeconds).HasColumnName("duration_seconds").IsRequired();
        builder.Property(question => question.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(question => question.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

        builder.OwnsMany(question => question.Options, options =>
        {
            options.ToTable("quiz_question_options");
            options.WithOwner().HasForeignKey(option => option.QuestionId)
                .HasConstraintName("fk_quiz_question_options_questions");
            options.HasKey(option => new { option.QuestionId, option.Position })
                .HasName("pk_quiz_question_options");
            options.Property(option => option.QuestionId).HasColumnName("question_id");
            options.Property(option => option.Position).HasColumnName("position").ValueGeneratedNever();
            options.Property(option => option.Text).HasColumnName("text")
                .HasMaxLength(QuizQuestion.OptionMaxLength)
                .IsRequired();
        });
    }
}
