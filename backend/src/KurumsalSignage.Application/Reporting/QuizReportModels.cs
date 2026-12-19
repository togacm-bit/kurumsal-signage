using System.Globalization;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Reporting;

public sealed record QuizReportSessionListItem(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int QuestionCount,
    int ParticipantCount,
    decimal? AverageCorrect);

public sealed record QuizReportListView(IReadOnlyList<QuizReportSessionListItem> Sessions);

public sealed record QuizReportParticipantView(
    Guid UserId,
    string DisplayName,
    int CorrectCount,
    int TotalQuestions,
    DateTimeOffset JoinedAtUtc);

public sealed record QuizReportOptionView(int OptionIndex, string Text, int AnswerCount);

public sealed record QuizReportQuestionView(
    Guid QuestionId,
    int Order,
    string Text,
    string CorrectAnswer,
    int CorrectAnswerCount,
    IReadOnlyList<QuizReportOptionView> Options);

public sealed record QuizReportDetailView(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int QuestionCount,
    int ParticipantCount,
    decimal? AverageCorrect,
    IReadOnlyList<QuizReportParticipantView> Participants,
    IReadOnlyList<QuizReportQuestionView> Questions);

public sealed record QuizReportExportFile(byte[] Content, string FileName, string ContentType);

public static class QuizReportRules
{
    public const int MaxSessions = 100;
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string EmptyAverageText = "—";

    private const string TurkishLowerAlphabet = "aâbcçdefgğhıijklmnoöprsştuüvyz";
    private const string TurkishUpperAlphabet = "AÂBCÇDEFGĞHIİJKLMNOÖPRSŞTUÜVYZ";

    private static readonly TimeZoneInfo IstanbulTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById(SafetyCounterCalculator.FactoryTimeZoneId);

    private static readonly Dictionary<char, int> LetterRanks = BuildLetterRanks();

    public static DateTimeOffset ToIstanbul(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc.ToUniversalTime(), IstanbulTimeZone);

    public static string FormatIstanbul(DateTimeOffset utc) =>
        ToIstanbul(utc).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    public static string ExportFileName(DateTimeOffset startedAtUtc) =>
        $"sinav-raporu-{ToIstanbul(startedAtUtc):yyyyMMdd-HHmm}.xlsx";

    public static decimal? AverageCorrect(int totalCorrect, int participantCount) =>
        participantCount <= 0
            ? null
            : Math.Round((decimal)totalCorrect / participantCount, 2, MidpointRounding.AwayFromZero);

    public static string FormatAverage(decimal? average) =>
        average is null
            ? EmptyAverageText
            : average.Value.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>
    /// Deterministik Türk alfabesi karşılaştırıcısı (büyük/küçük harf duyarsız; ICU'ya bağımlı değil).
    /// A→Z sırası Türk alfabesidir; alfabe dışı karakterler harflerden sonra ordinal sıralanır.
    /// </summary>
    public static int CompareTurkishNames(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        var length = Math.Min(left.Length, right.Length);
        for (var index = 0; index < length; index++)
        {
            var leftChar = left[index];
            var rightChar = right[index];
            if (leftChar == rightChar)
            {
                continue;
            }

            var rankComparison = RankOf(leftChar).CompareTo(RankOf(rightChar));
            if (rankComparison != 0)
            {
                return rankComparison;
            }
        }

        var lengthComparison = left.Length.CompareTo(right.Length);
        return lengthComparison != 0
            ? lengthComparison
            : string.CompareOrdinal(left, right);
    }

    private static int RankOf(char character)
    {
        if (LetterRanks.TryGetValue(character, out var rank))
        {
            return rank;
        }

        return 10_000 + character;
    }

    private static Dictionary<char, int> BuildLetterRanks()
    {
        var ranks = new Dictionary<char, int>();
        for (var index = 0; index < TurkishLowerAlphabet.Length; index++)
        {
            ranks[TurkishLowerAlphabet[index]] = index;
            ranks[TurkishUpperAlphabet[index]] = index;
        }

        return ranks;
    }
}

public static class QuizReportErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError SessionNotFound() =>
        new("quiz_report_not_found", "Sınav bulunamadı.");

    public static ServiceError InvalidRequest() =>
        new("quiz_report_invalid_request", "Geçersiz istek.");

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
