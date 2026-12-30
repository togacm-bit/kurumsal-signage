using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.Application.Audit;

public sealed record ConsentStatus(bool AudioGranted, bool VideoGranted);

public interface IConsentStatusReader
{
    Task<ConsentStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Kullanıcının güncel Ses/Görüntü rıza durumunu mevcut ekle-yalnızca olaylardan türetir.</summary>
public sealed class ConsentStatusReader : IConsentStatusReader
{
    private readonly IConsentLogRepository _consents;

    public ConsentStatusReader(IConsentLogRepository consents) => _consents = consents;

    public async Task<ConsentStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var entries = await _consents.ListAsync(userId, cancellationToken);
        var audio = false;
        var video = false;
        var seenAudio = false;
        var seenVideo = false;
        foreach (var entry in entries)
        {
            if (entry.ConsentType == ConsentLogEntry.TypeAudio && !seenAudio)
            {
                seenAudio = true;
                audio = entry.Event == ConsentLogEntry.EventGranted;
            }
            else if (entry.ConsentType == ConsentLogEntry.TypeVideo && !seenVideo)
            {
                seenVideo = true;
                video = entry.Event == ConsentLogEntry.EventGranted;
            }
        }

        return new ConsentStatus(audio, video);
    }
}
