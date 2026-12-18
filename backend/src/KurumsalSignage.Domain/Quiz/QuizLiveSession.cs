namespace KurumsalSignage.Domain.Quiz;

/// <summary>
/// Canlı sınav oturumu (spec 0011 R-1, R-2, R-6). Aynı anda en fazla bir aktif sınav bulunur;
/// kalıcılık katmanı bunu koşullu benzersiz indeksle garanti eder. Soru içerikleri başlatmada
/// snapshot olarak sabitlenir; süre sunucudaki UTC zamana göre değerlendirilir.
/// </summary>
public sealed class QuizLiveSession
{
    public const int MinQuestions = 1;
    public const int MaxQuestions = 50;

    private QuizLiveSession()
    {
    }

    private QuizLiveSession(
        Guid id,
        DateTimeOffset startedAtUtc,
        IReadOnlyList<QuizLiveQuestionSnapshot> snapshots)
    {
        Id = id;
        StartedAtUtc = startedAtUtc;
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            Questions.Add(new QuizLiveQuestion(
                Guid.CreateVersion7(),
                id,
                index + 1,
                snapshot.Text,
                snapshot.Options,
                snapshot.CorrectOptionIndex,
                snapshot.DurationSeconds));
        }
    }

    public Guid Id { get; private set; }

    public DateTimeOffset StartedAtUtc { get; private set; }

    public DateTimeOffset? EndedAtUtc { get; private set; }

    public List<QuizLiveQuestion> Questions { get; private set; } = [];

    public bool IsActive => EndedAtUtc is null;

    public QuizLiveQuestion? CurrentQuestion =>
        Questions
            .Where(question => question.OpenedAtUtc is not null)
            .OrderBy(question => question.Order)
            .LastOrDefault();

    public static QuizLiveSession Start(
        IEnumerable<QuizLiveQuestionSnapshot> snapshots,
        DateTimeOffset startedAtUtc)
    {
        if (snapshots is null)
        {
            throw new ArgumentNullException(nameof(snapshots));
        }

        var list = snapshots.ToList();
        if (list.Count is < MinQuestions or > MaxQuestions)
        {
            throw new ArgumentException(
                $"Canlı sınav {MinQuestions} ile {MaxQuestions} arasında soru içermelidir.",
                nameof(snapshots));
        }

        if (list.Select(snapshot => snapshot.SourceQuestionId).Distinct().Count() != list.Count)
        {
            throw new ArgumentException("Aynı soru canlı sınavda birden fazla kez kullanılamaz.", nameof(snapshots));
        }

        foreach (var snapshot in list)
        {
            ValidateSnapshot(snapshot);
        }

        var utc = startedAtUtc.ToUniversalTime();
        var session = new QuizLiveSession(Guid.CreateVersion7(), utc, list);
        session.Questions[0].Open(utc);
        return session;
    }

    public bool IsQuestionOpen(DateTimeOffset nowUtc)
    {
        var current = CurrentQuestion;
        return current is not null && current.IsOpenAt(nowUtc);
    }

    public void CloseQuestion(DateTimeOffset nowUtc)
    {
        EnsureActive();
        var current = CurrentQuestion;
        if (current is null || current.OpenedAtUtc is null || current.ClosedAtUtc is not null)
        {
            throw new InvalidOperationException("Açık soru yok.");
        }

        var utc = nowUtc.ToUniversalTime();
        if (utc < current.OpenedAtUtc.Value)
        {
            throw new ArgumentOutOfRangeException(nameof(nowUtc), "Kapatma zamanı açılıştan önce olamaz.");
        }

        current.Close(utc);
    }

    public void OpenNext(DateTimeOffset nowUtc)
    {
        EnsureActive();
        var utc = nowUtc.ToUniversalTime();
        var current = CurrentQuestion;
        if (current is { OpenedAtUtc: not null, ClosedAtUtc: null })
        {
            if (utc < current.DeadlineUtc)
            {
                throw new InvalidOperationException("Açık soru kapanmadan sonraki soruya geçilemez.");
            }

            current.Close(current.DeadlineUtc);
        }

        var next = Questions
            .OrderBy(question => question.Order)
            .FirstOrDefault(question => question.OpenedAtUtc is null);
        if (next is null)
        {
            throw new InvalidOperationException("Sonraki soru yok.");
        }

        next.Open(utc);
    }

    public void End(DateTimeOffset nowUtc)
    {
        EnsureActive();
        var utc = nowUtc.ToUniversalTime();
        if (utc < StartedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(nowUtc), "Bitiş zamanı başlangıçtan önce olamaz.");
        }

        var current = CurrentQuestion;
        if (current is { OpenedAtUtc: not null, ClosedAtUtc: null })
        {
            current.Close(utc);
        }

        EndedAtUtc = utc;
    }

    /// <summary>Doğru cevap başına 1 puan; hız bonusu yoktur. Toplam, doğru cevap sayısıdır.</summary>
    public int CorrectCount(IEnumerable<QuizLiveAnswer> answers)
    {
        if (answers is null)
        {
            throw new ArgumentNullException(nameof(answers));
        }

        return answers.Count(answer => answer.SessionId == Id && answer.IsCorrect);
    }

    private void EnsureActive()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Sınav zaten bitmiş.");
        }
    }

    private static void ValidateSnapshot(QuizLiveQuestionSnapshot snapshot)
    {
        if (snapshot is null)
        {
            throw new ArgumentException("Soru snapshot'ı boş olamaz.", nameof(snapshot));
        }

        if (snapshot.SourceQuestionId == Guid.Empty)
        {
            throw new ArgumentException("Kaynak soru kimliği gerekli.", nameof(snapshot));
        }

        if (snapshot.Text is null || snapshot.Text.Length is 0 or > QuizQuestion.TextMaxLength)
        {
            throw new ArgumentException(
                $"Soru metni 1 ile {QuizQuestion.TextMaxLength} karakter arasında olmalıdır.",
                nameof(snapshot));
        }

        if (snapshot.Options is null || snapshot.Options.Count is < QuizQuestion.MinOptions or > QuizQuestion.MaxOptions)
        {
            throw new ArgumentException(
                $"Soru {QuizQuestion.MinOptions} ile {QuizQuestion.MaxOptions} arasında seçenek içermelidir.",
                nameof(snapshot));
        }

        if (snapshot.Options.Any(option => option is null || option.Length is 0 or > QuizQuestion.OptionMaxLength))
        {
            throw new ArgumentException(
                $"Her seçenek 1 ile {QuizQuestion.OptionMaxLength} karakter arasında olmalıdır.",
                nameof(snapshot));
        }

        if (snapshot.CorrectOptionIndex < 0 || snapshot.CorrectOptionIndex >= snapshot.Options.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Doğru cevap dolu seçeneklerden biri olmalıdır.");
        }

        if (snapshot.DurationSeconds is < QuizQuestion.MinDurationSeconds or > QuizQuestion.MaxDurationSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(snapshot),
                $"Süre {QuizQuestion.MinDurationSeconds} ile {QuizQuestion.MaxDurationSeconds} saniye arasında tam sayı olmalıdır.");
        }
    }
}

/// <summary>Canlı sınava başlatma anında kopyalanan soru içeriği.</summary>
public sealed record QuizLiveQuestionSnapshot(
    Guid SourceQuestionId,
    string Text,
    IReadOnlyList<string> Options,
    int CorrectOptionIndex,
    int DurationSeconds);

/// <summary>
/// Canlı sınavdaki soru (tablo: quiz_live_questions). Bankadaki sorudan bağımsız snapshot
/// olarak saklanır; süre UTC takip edilir.
/// </summary>
public sealed class QuizLiveQuestion
{
    private QuizLiveQuestion()
    {
    }

    internal QuizLiveQuestion(
        Guid id,
        Guid sessionId,
        int order,
        string text,
        IReadOnlyList<string> options,
        int correctOptionIndex,
        int durationSeconds)
    {
        Id = id;
        SessionId = sessionId;
        Order = order;
        Text = text;
        CorrectOptionIndex = correctOptionIndex;
        DurationSeconds = durationSeconds;
        for (var index = 0; index < options.Count; index++)
        {
            Options.Add(new QuizLiveQuestionOption(id, index, options[index]));
        }
    }

    public Guid Id { get; private set; }

    public Guid SessionId { get; private set; }

    public int Order { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public List<QuizLiveQuestionOption> Options { get; private set; } = [];

    public int CorrectOptionIndex { get; private set; }

    public int DurationSeconds { get; private set; }

    public DateTimeOffset? OpenedAtUtc { get; private set; }

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public IReadOnlyList<string> OptionTexts =>
        Options.OrderBy(option => option.OptionIndex).Select(option => option.Text).ToList();

    public string CorrectAnswerLetter => QuizQuestion.LetterFor(CorrectOptionIndex);

    public DateTimeOffset DeadlineUtc =>
        OpenedAtUtc is null
            ? throw new InvalidOperationException("Soru henüz açılmadı.")
            : OpenedAtUtc.Value.AddSeconds(DurationSeconds);

    public bool IsOpenAt(DateTimeOffset nowUtc) =>
        OpenedAtUtc is not null
        && ClosedAtUtc is null
        && nowUtc.ToUniversalTime() < OpenedAtUtc.Value.AddSeconds(DurationSeconds);

    public int RemainingSeconds(DateTimeOffset nowUtc)
    {
        if (OpenedAtUtc is null || ClosedAtUtc is not null)
        {
            return 0;
        }

        var remaining = (OpenedAtUtc.Value.AddSeconds(DurationSeconds) - nowUtc.ToUniversalTime()).TotalSeconds;
        return remaining <= 0 ? 0 : (int)Math.Ceiling(remaining);
    }

    internal void Open(DateTimeOffset openedAtUtc)
    {
        OpenedAtUtc = openedAtUtc.ToUniversalTime();
        ClosedAtUtc = null;
    }

    internal void Close(DateTimeOffset closedAtUtc)
    {
        ClosedAtUtc = closedAtUtc.ToUniversalTime();
    }
}

/// <summary>Canlı sınav seçeneği (tablo: quiz_live_question_options; OptionIndex 0..5 → A..F).</summary>
public sealed class QuizLiveQuestionOption
{
    private QuizLiveQuestionOption()
    {
    }

    internal QuizLiveQuestionOption(Guid questionId, int optionIndex, string text)
    {
        QuestionId = questionId;
        OptionIndex = optionIndex;
        Text = text;
    }

    public Guid QuestionId { get; private set; }

    public int OptionIndex { get; private set; }

    public string Text { get; private set; } = string.Empty;
}

/// <summary>Sınav başına tek katılımcı kaydı (tablo: quiz_live_participations). Katılımcı ayrılamaz.</summary>
public sealed class QuizLiveParticipation
{
    public const int DisplayNameMaxLength = 128;

    private QuizLiveParticipation()
    {
    }

    private QuizLiveParticipation(
        Guid id,
        Guid sessionId,
        Guid userId,
        string displayName,
        DateTimeOffset joinedAtUtc)
    {
        Id = id;
        SessionId = sessionId;
        UserId = userId;
        DisplayName = displayName;
        JoinedAtUtc = joinedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid SessionId { get; private set; }

    public Guid UserId { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    public DateTimeOffset JoinedAtUtc { get; private set; }

    public static QuizLiveParticipation Create(
        Guid sessionId,
        Guid userId,
        string displayName,
        DateTimeOffset joinedAtUtc)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Sınav kimliği gerekli.", nameof(sessionId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği gerekli.", nameof(userId));
        }

        if (displayName is null)
        {
            throw new ArgumentNullException(nameof(displayName));
        }

        if (displayName.Length is 0 or > DisplayNameMaxLength)
        {
            throw new ArgumentException(
                $"Görünen ad 1 ile {DisplayNameMaxLength} karakter arasında olmalıdır.",
                nameof(displayName));
        }

        return new QuizLiveParticipation(Guid.CreateVersion7(), sessionId, userId, displayName, joinedAtUtc.ToUniversalTime());
    }
}

/// <summary>
/// Katılımcının bir canlı sınav sorusuna tek cevabı (tablo: quiz_live_answers). Soru başına
/// kullanıcı başına tek cevaptır; puan doğru cevap başına 1'dir, hız etkisi yoktur.
/// </summary>
public sealed class QuizLiveAnswer
{
    private QuizLiveAnswer()
    {
    }

    private QuizLiveAnswer(
        Guid id,
        Guid sessionId,
        Guid questionId,
        Guid userId,
        int selectedOptionIndex,
        DateTimeOffset answeredAtUtc,
        bool isCorrect)
    {
        Id = id;
        SessionId = sessionId;
        QuestionId = questionId;
        UserId = userId;
        SelectedOptionIndex = selectedOptionIndex;
        AnsweredAtUtc = answeredAtUtc;
        IsCorrect = isCorrect;
    }

    public Guid Id { get; private set; }

    public Guid SessionId { get; private set; }

    public Guid QuestionId { get; private set; }

    public Guid UserId { get; private set; }

    public int SelectedOptionIndex { get; private set; }

    public DateTimeOffset AnsweredAtUtc { get; private set; }

    public bool IsCorrect { get; private set; }

    public static QuizLiveAnswer Create(
        QuizLiveQuestion question,
        Guid userId,
        int selectedOptionIndex,
        DateTimeOffset answeredAtUtc)
    {
        if (question is null)
        {
            throw new ArgumentNullException(nameof(question));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği gerekli.", nameof(userId));
        }

        if (selectedOptionIndex < 0 || selectedOptionIndex >= question.Options.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(selectedOptionIndex),
                "Seçilen seçenek sorunun seçenekleri arasında olmalıdır.");
        }

        return new QuizLiveAnswer(
            Guid.CreateVersion7(),
            question.SessionId,
            question.Id,
            userId,
            selectedOptionIndex,
            answeredAtUtc.ToUniversalTime(),
            selectedOptionIndex == question.CorrectOptionIndex);
    }
}
