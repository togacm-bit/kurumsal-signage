using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.UnitTests.Training;

public sealed class TrainingMediaDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private static TrainingSession ActiveSession() =>
        TrainingSession.Start("Toplantı eğitimi", null, ["ppe"], [], Now);

    [Fact]
    public void Session_MediaChannel_OpenCloseAndEndReset()
    {
        var session = ActiveSession();
        Assert.False(session.MediaChannelOpen);

        session.OpenMediaChannel();
        Assert.True(session.MediaChannelOpen);
        session.CloseMediaChannel();
        Assert.False(session.MediaChannelOpen);

        session.OpenMediaChannel();
        session.End(Now.AddMinutes(10));
        Assert.False(session.MediaChannelOpen);
        Assert.Throws<InvalidOperationException>(() => session.OpenMediaChannel());
    }

    [Fact]
    public void FloorParticipant_RequestGrant_ValidatesState()
    {
        var sessionId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var floor = TrainingFloorParticipant.Request(sessionId, userId, "Ayşe Yılmaz", Now);

        Assert.Equal(TrainingFloorState.Pending, floor.State);
        Assert.False(floor.IsGranted);
        Assert.Null(floor.GrantId);
        Assert.Null(floor.GrantedAtUtc);

        floor.Grant(Now.AddSeconds(5));
        Assert.Equal(TrainingFloorState.Granted, floor.State);
        Assert.True(floor.IsGranted);
        Assert.NotNull(floor.GrantId);
        Assert.Equal(Now.AddSeconds(5), floor.GrantedAtUtc);
        Assert.Throws<InvalidOperationException>(() => floor.Grant(Now.AddSeconds(10)));

        Assert.Throws<ArgumentException>(() => TrainingFloorParticipant.Request(Guid.Empty, userId, "Ad", Now));
        Assert.Throws<ArgumentException>(() => TrainingFloorParticipant.Request(sessionId, Guid.Empty, "Ad", Now));
        Assert.Throws<ArgumentException>(() => TrainingFloorParticipant.Request(sessionId, userId, " ", Now));

        var job = TrainingMediaCleanupJob.Create(
            sessionId,
            userId,
            floor.GrantId,
            "training-x-floor-y-z",
            "user-z",
            TrainingMediaCleanupJob.KindRemoveParticipant,
            Now);
        job.IncrementAttempts();
        Assert.Equal(1, job.Attempts);
        Assert.Throws<ArgumentException>(() => TrainingMediaCleanupJob.Create(
            sessionId, userId, null, "room", null, TrainingMediaCleanupJob.KindRemoveParticipant, Now));
    }
}
