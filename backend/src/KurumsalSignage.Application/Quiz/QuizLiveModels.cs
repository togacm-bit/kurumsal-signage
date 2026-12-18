using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Quiz;

public sealed record QuizLiveActor(Guid UserId, string DisplayName, UserRole Role);

public sealed record QuizLiveStartRequest(IReadOnlyList<Guid>? QuestionIds);

public sealed record QuizLiveAnswerRequest(Guid QuestionId, int SelectedOptionIndex);

public sealed record QuizLiveQuestionView(
    Guid Id,
    int Order,
    int TotalQuestions,
    string Text,
    IReadOnlyList<string> Options,
    bool IsOpen,
    int DurationSeconds,
    int RemainingSeconds,
    string? CorrectAnswer);

public sealed record QuizLivePublicView(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    QuizLiveQuestionView? CurrentQuestion);

public sealed record QuizLiveQuestionDistributionView(
    int TotalParticipants,
    int AnsweredCount,
    IReadOnlyList<int> OptionCounts);

public sealed record QuizLiveTrainerQuestionView(
    QuizLiveQuestionView Question,
    QuizLiveQuestionDistributionView Distribution);

public sealed record QuizLiveTrainerSummaryParticipantView(
    Guid UserId,
    string DisplayName,
    int CorrectCount,
    int TotalQuestions);

public sealed record QuizLiveTrainerSummaryView(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int TotalQuestions,
    IReadOnlyList<QuizLiveTrainerSummaryParticipantView> Participants);

public sealed record QuizLiveTrainerView(
    Guid? ActiveSessionId,
    DateTimeOffset? ActiveStartedAtUtc,
    QuizLiveTrainerQuestionView? CurrentQuestion,
    QuizLiveTrainerSummaryView? LastEnded);

public sealed record QuizLiveParticipantResultView(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int CorrectCount,
    int TotalQuestions);

public sealed record QuizLiveParticipantView(
    Guid? ActiveSessionId,
    DateTimeOffset? ActiveStartedAtUtc,
    bool HasJoined,
    QuizLiveQuestionView? CurrentQuestion,
    int? MyAnswerOptionIndex,
    bool? MyAnswerCorrect,
    QuizLiveParticipantResultView? LastFinished);

public static class QuizLiveRules
{
    public const int MinQuestions = Domain.Quiz.QuizLiveSession.MinQuestions;
    public const int MaxQuestions = Domain.Quiz.QuizLiveSession.MaxQuestions;
}

public static class QuizLiveErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError EmptySelection() =>
        new("quiz_live_empty_selection", "En az bir soru seçmelisiniz.");

    public static ServiceError TooManyQuestions() =>
        new("quiz_live_too_many_questions", "Canlı sınav en fazla 50 soru içerebilir.");

    public static ServiceError DuplicateQuestion() =>
        new("quiz_live_duplicate_question", "Aynı soru canlı sınavda birden fazla kez kullanılamaz.");

    public static ServiceError QuestionNotFound() =>
        new("quiz_live_question_not_found", "Seçilen sorulardan biri bulunamadı.");

    public static ServiceError AlreadyActive() =>
        new("quiz_live_already_active", "Zaten aktif bir canlı sınav var.");

    public static ServiceError NoActiveQuiz() =>
        new("quiz_live_no_active", "Aktif canlı sınav yok.");

    public static ServiceError NotJoined() =>
        new("quiz_live_not_joined", "Önce sınava katılmalısınız.");

    public static ServiceError AlreadyAnswered() =>
        new("quiz_live_already_answered", "Bu soruya zaten cevap verdiniz.");

    public static ServiceError QuestionClosed() =>
        new("quiz_live_question_closed", "Soru kapandı; cevap kabul edilmiyor.");

    public static ServiceError InvalidOption() =>
        new("quiz_live_invalid_option", "Geçersiz seçenek.");

    public static ServiceError InvalidRequest() =>
        new("quiz_live_invalid_request", "Geçersiz istek.");

    public static ServiceError InvalidState(string message) =>
        new("quiz_live_invalid_state", message);

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
