using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.Application.Reporting.Abstractions;

/// <summary>Bitmiş sınav listesi satırı (salt-okunur projeksiyon).</summary>
public sealed record QuizReportSummaryRow(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int QuestionCount,
    int ParticipantCount,
    int TotalCorrect);

/// <summary>Tek bitmiş sınavın rapor için salt-okunur kaynağı (snapshot sorular + katılımcı + cevaplar).</summary>
public sealed record QuizReportDetailRow(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    IReadOnlyList<QuizLiveQuestion> Questions,
    IReadOnlyList<QuizLiveParticipation> Participations,
    IReadOnlyList<QuizLiveAnswer> Answers);

/// <summary>Reporting modülünün quiz tabloları üzerindeki salt-okunur projeksiyonu (spec 0012 R-1..R-3).</summary>
public interface IQuizReportRepository
{
    Task<IReadOnlyList<QuizReportSummaryRow>> ListEndedAsync(int limit, CancellationToken cancellationToken);

    Task<QuizReportDetailRow?> FindEndedDetailAsync(Guid sessionId, CancellationToken cancellationToken);
}
