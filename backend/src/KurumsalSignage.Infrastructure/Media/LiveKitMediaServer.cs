using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;

namespace KurumsalSignage.Infrastructure.Media;

public sealed class LiveKitMediaServer : ITrainingMediaServer
{
    private readonly LiveKitMediaOptions _options;
    private readonly LiveKitTokenSigner _signer;
    private readonly LiveKitAdminClient _admin;

    public LiveKitMediaServer(
        LiveKitMediaOptions options,
        LiveKitTokenSigner signer,
        LiveKitAdminClient admin)
    {
        _options = options;
        _signer = signer;
        _admin = admin;
    }

    public bool IsAvailable => _options.IsAvailable;

    public string Url => _options.Url;

    public int TokenTtlSeconds => _options.TokenTtlSeconds;

    public TrainingMediaToken IssueToken(TrainingMediaTokenGrant grant) =>
        new(_signer.CreateAccessToken(grant), grant.ExpiresAtUtc);

    public Task<bool> UpdateParticipantAsync(
        string room,
        string identity,
        bool canPublish,
        bool canSubscribe,
        IReadOnlyList<string> canPublishSources,
        CancellationToken cancellationToken) =>
        _admin.UpdateParticipantAsync(room, identity, canPublish, canSubscribe, canPublishSources, cancellationToken);

    public Task<bool> RemoveParticipantAsync(string room, string identity, CancellationToken cancellationToken) =>
        _admin.RemoveParticipantAsync(room, identity, cancellationToken);

    public Task<bool> DeleteRoomAsync(string room, CancellationToken cancellationToken) =>
        _admin.DeleteRoomAsync(room, cancellationToken);
}
