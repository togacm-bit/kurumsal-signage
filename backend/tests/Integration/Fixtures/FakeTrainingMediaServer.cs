using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;

namespace KurumsalSignage.IntegrationTests.Fixtures;

public sealed record FakeMediaCall(string Kind, string Room, string? Identity, IReadOnlyList<string>? Sources = null, bool? CanPublish = null);

public sealed class FakeTrainingMediaServer : ITrainingMediaServer
{
    private int _tokens;

    public bool Available { get; set; } = true;

    public string Url { get; set; } = "wss://livekit.test";

    public int TokenTtlSeconds { get; set; } = 120;

    public bool FailUpdate { get; set; }

    public bool FailRemove { get; set; }

    public bool FailDelete { get; set; }

    public List<TrainingMediaTokenGrant> Grants { get; } = [];

    public List<FakeMediaCall> Calls { get; } = [];

    public bool IsAvailable => Available;

    public TrainingMediaToken IssueToken(TrainingMediaTokenGrant grant)
    {
        Grants.Add(grant);
        var value = $"fake-token-{++_tokens}";
        return new TrainingMediaToken(value, grant.ExpiresAtUtc);
    }

    public Task<bool> UpdateParticipantAsync(
        string room,
        string identity,
        bool canPublish,
        bool canSubscribe,
        IReadOnlyList<string> canPublishSources,
        CancellationToken cancellationToken)
    {
        Calls.Add(new FakeMediaCall("update", room, identity, canPublishSources.ToList(), canPublish));
        return Task.FromResult(!FailUpdate);
    }

    public Task<bool> RemoveParticipantAsync(string room, string identity, CancellationToken cancellationToken)
    {
        Calls.Add(new FakeMediaCall("remove", room, identity));
        return Task.FromResult(!FailRemove);
    }

    public Task<bool> DeleteRoomAsync(string room, CancellationToken cancellationToken)
    {
        Calls.Add(new FakeMediaCall("delete", room, null));
        return Task.FromResult(!FailDelete);
    }
}
