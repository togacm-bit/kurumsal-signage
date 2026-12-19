namespace KurumsalSignage.Application.Quiz.Abstractions;

/// <summary>
/// Canlı sınav durum değişikliklerinin gerçek zamanlı yayını (spec 0011 R-2, R-4, R-7).
/// Genel görünüm tüm kimlikli bağlantılara, eğitmen görünümü yalnız eğitmen grubuna,
/// katılımcı görünümü yalnız ilgili kullanıcının grubuna gider.
/// </summary>
public interface IQuizLiveNotifier
{
    Task PublishPublicAsync(QuizLivePublicView? active, CancellationToken cancellationToken);

    Task PublishTrainerAsync(QuizLiveTrainerView? active, CancellationToken cancellationToken);

    Task PublishParticipantAsync(
        Guid userId,
        QuizLiveParticipantView? view,
        CancellationToken cancellationToken);
}
