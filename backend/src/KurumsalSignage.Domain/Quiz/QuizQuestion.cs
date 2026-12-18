namespace KurumsalSignage.Domain.Quiz;

/// <summary>
/// Çoktan seçmeli sınav sorusu (spec 0010 R-1, R-2): metin 1–500, 2–6 seçenek (her biri 1–200),
/// tek doğru cevap ve 5–120 saniye süre (varsayılan 20). Seçenek harfleri A–F sıralıdır.
/// </summary>
public sealed class QuizQuestion
{
    public const int TextMaxLength = 500;
    public const int OptionMaxLength = 200;
    public const int MinOptions = 2;
    public const int MaxOptions = 6;
    public const int MinDurationSeconds = 5;
    public const int MaxDurationSeconds = 120;
    public const int DefaultDurationSeconds = 20;

    private QuizQuestion()
    {
    }

    private QuizQuestion(
        Guid id,
        string text,
        IReadOnlyList<string> options,
        int correctOptionIndex,
        int durationSeconds,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        Text = text;
        CorrectOptionIndex = correctOptionIndex;
        DurationSeconds = durationSeconds;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        for (var index = 0; index < options.Count; index++)
        {
            Options.Add(new QuizQuestionOption(id, index + 1, options[index]));
        }
    }

    public Guid Id { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public List<QuizQuestionOption> Options { get; private set; } = [];

    public int CorrectOptionIndex { get; private set; }

    public int DurationSeconds { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<string> OptionTexts =>
        Options.OrderBy(option => option.Position).Select(option => option.Text).ToList();

    public string CorrectAnswerLetter => LetterFor(CorrectOptionIndex);

    public static QuizQuestion Create(
        string text,
        IEnumerable<string> options,
        int correctOptionIndex,
        int? durationSeconds,
        DateTimeOffset nowUtc)
    {
        var validated = Validate(text, options, correctOptionIndex, durationSeconds, out var duration);
        var utc = nowUtc.ToUniversalTime();
        return new QuizQuestion(
            Guid.CreateVersion7(),
            text,
            validated,
            correctOptionIndex,
            duration,
            utc,
            utc);
    }

    public void Update(
        string text,
        IEnumerable<string> options,
        int correctOptionIndex,
        int? durationSeconds,
        DateTimeOffset nowUtc)
    {
        var validated = Validate(text, options, correctOptionIndex, durationSeconds, out var duration);
        Text = text;
        CorrectOptionIndex = correctOptionIndex;
        DurationSeconds = duration;
        Options.Clear();
        for (var index = 0; index < validated.Count; index++)
        {
            Options.Add(new QuizQuestionOption(Id, index + 1, validated[index]));
        }

        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public static string LetterFor(int zeroBasedIndex)
    {
        if (zeroBasedIndex is < 0 or >= MaxOptions)
        {
            throw new ArgumentOutOfRangeException(nameof(zeroBasedIndex), "Seçenek sırası 0 ile 5 arasında olmalıdır.");
        }

        return ((char)('A' + zeroBasedIndex)).ToString();
    }

    public static bool TryParseAnswerLetter(string? letter, out int zeroBasedIndex)
    {
        zeroBasedIndex = -1;
        var normalized = (letter ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length != 1 || normalized[0] is < 'A' or > 'F')
        {
            return false;
        }

        zeroBasedIndex = normalized[0] - 'A';
        return true;
    }

    private static IReadOnlyList<string> Validate(
        string text,
        IEnumerable<string> options,
        int correctOptionIndex,
        int? durationSeconds,
        out int duration)
    {
        if (text is null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        if (text.Length is 0 or > TextMaxLength)
        {
            throw new ArgumentException($"Soru metni 1 ile {TextMaxLength} karakter arasında olmalıdır.", nameof(text));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        var list = options.ToList();
        if (list.Count is < MinOptions or > MaxOptions)
        {
            throw new ArgumentException($"Soru {MinOptions} ile {MaxOptions} arasında seçenek içermelidir.", nameof(options));
        }

        if (list.Any(option => option is null || option.Length is 0 or > OptionMaxLength))
        {
            throw new ArgumentException($"Her seçenek 1 ile {OptionMaxLength} karakter arasında olmalıdır.", nameof(options));
        }

        if (correctOptionIndex < 0 || correctOptionIndex >= list.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(correctOptionIndex), "Doğru cevap dolu seçeneklerden biri olmalıdır.");
        }

        duration = durationSeconds ?? DefaultDurationSeconds;
        if (duration is < MinDurationSeconds or > MaxDurationSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationSeconds),
                $"Süre {MinDurationSeconds} ile {MaxDurationSeconds} saniye arasında tam sayı olmalıdır.");
        }

        return list;
    }
}

/// <summary>Soru seçeneği satırı (tablo: quiz_question_options; Position 1..6 → A..F).</summary>
public sealed class QuizQuestionOption
{
    private QuizQuestionOption()
    {
    }

    internal QuizQuestionOption(Guid questionId, int position, string text)
    {
        QuestionId = questionId;
        Position = position;
        Text = text;
    }

    public Guid QuestionId { get; private set; }

    public int Position { get; private set; }

    public string Text { get; private set; } = string.Empty;
}
