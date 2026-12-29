using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TrainingMediaTests : IdentityTestBase
{
    private const string CurrentUrl = "/api/training/media/current";
    private const string OpenUrl = "/api/training/media/channel/open";
    private const string CloseUrl = "/api/training/media/channel/close";
    private const string RequestUrl = "/api/training/media/floor/request";
    private const string WithdrawUrl = "/api/training/media/floor/withdraw";
    private const string GrantUrl = "/api/training/media/floor/grant";
    private const string RevokeUrl = "/api/training/media/floor/revoke";
    private const string ConsentCheckUrl = "/api/training/media/consent/check";
    private const string TokenUrl = "/api/training/media/token";
    private const string HubUrl = "https://localhost/hubs/training";

    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTrainingMediaServer _media = new();

    public TrainingMediaTests(PostgresFixture postgres) : base(postgres)
    {
    }

    protected override SignageApiFactory CreateFactory() => new(ConnectionString)
    {
        MediaSettings = new Dictionary<string, string?>
        {
            ["Training:Media:LiveKitUrl"] = "wss://livekit.test",
            ["Training:Media:LiveKitApiKey"] = "devkey",
            ["Training:Media:LiveKitApiSecret"] = "secret",
            ["Training:Media:TokenTtlSeconds"] = "120"
        },
        TrainingMediaServer = _media
    };

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private async Task<Guid> UserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> ReadSessionIdAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> StartSessionAsync(HttpClient admin)
    {
        using var started = await PostAsync(admin, "/api/training/sessions", new
        {
            title = "Toplantılı eğitim",
            description = "Canlı medya kanalı",
            equipmentIds = new[] { "ppe" }
        });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        return await ReadSessionIdAsync(started);
    }

    private async Task<Guid> JoinAsync(HttpClient participant)
    {
        using var joined = await PostWithoutBodyAsync(participant, "/api/training/participation/join");
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        return await UserIdAsync(participant);
    }

    private async Task GrantConsentAsync(HttpClient client, string type)
    {
        using var response = await PostAsync(client, "/api/consent/events", new { type, @event = "granted" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task WithdrawConsentAsync(HttpClient client, string type)
    {
        using var response = await PostAsync(client, "/api/consent/events", new { type, @event = "withdrawn" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<JsonElement> ReadCurrentAsync(HttpClient client)
    {
        using var response = await client.GetAsync(CurrentUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.Clone();
    }

    private async Task<HttpResponseMessage> PostTokenAsync(HttpClient client, string room, Guid? participantUserId = null)
    {
        object body = participantUserId is null
            ? new { room }
            : new { room, participantUserId = participantUserId.ToString() };
        return await PostAsync(client, TokenUrl, body);
    }

    private static async Task<string> ReadTitleAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("title").GetString() ?? string.Empty;
    }

    private async Task<List<string>> AuditActionsAsync(string action)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT action FROM audit_logs WHERE action = @action ORDER BY occurred_at_utc, id",
            connection);
        command.Parameters.AddWithValue("action", action);
        var actions = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString(0));
        }

        return actions;
    }

    private async Task<long> CleanupJobCountAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM training_media_cleanup_jobs", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private async Task<int> MaxCleanupAttemptsAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COALESCE(max(attempts), 0) FROM training_media_cleanup_jobs",
            connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task<int> ProcessCleanupAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<TrainingMediaCleanupProcessor>();
        return await processor.ProcessOnceAsync(CancellationToken.None);
    }

    private async Task AddCleanupJobAsync(TrainingMediaCleanupJob job)
    {
        using var scope = Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        repository.AddCleanupJob(job);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    private async Task GrantFloorAsync(HttpClient admin, HttpClient participant)
    {
        var userId = await UserIdAsync(participant);
        using var granted = await PostAsync(admin, GrantUrl, new { userId = userId.ToString() });
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
    }

    private async Task RequestFloorAsync(HttpClient participant)
    {
        using var requested = await PostWithoutBodyAsync(participant, RequestUrl);
        Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
    }

    [Fact]
    public async Task Channel_OpenClose_RequiresTrainer_Audits_AndCleansFloor()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "media-specialist", UserRole.SafetySpecialist);
        var (participant, _) = await CreateActiveUserAsync(admin, "media-participant", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "media-viewer", UserRole.Viewer);
        var anonymous = await CreateClientAndWaitAsync();
        var sessionId = await StartSessionAsync(admin);

        using (var opened = await PostWithoutBodyAsync(admin, OpenUrl))
        {
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
            using var json = await ReadJsonAsync(opened);
            Assert.True(json.RootElement.GetProperty("channelOpen").GetBoolean());
        }

        Assert.Single(await AuditActionsAsync("training_media_channel_open"));

        using (var closed = await PostWithoutBodyAsync(specialist, CloseUrl))
        {
            Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
            using var json = await ReadJsonAsync(closed);
            Assert.False(json.RootElement.GetProperty("channelOpen").GetBoolean());
        }

        Assert.Single(await AuditActionsAsync("training_media_channel_close"));
        Assert.Contains(_media.Calls, call => call.Kind == "delete" && call.Room == $"training-{sessionId}");

        using (var denied = await PostWithoutBodyAsync(participant, OpenUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        using (var viewerDenied = await PostWithoutBodyAsync(viewer, OpenUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerDenied.StatusCode);
        }

        using (var anonymousDenied = await SignageApiFactory.SendJsonAsync(anonymous, HttpMethod.Post, OpenUrl, null, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousDenied.StatusCode);
        }

        // Kanal yeniden açılır; floor verilir; kapatınca floor ve odalar temizlenir.
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        await JoinAsync(participant);
        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);
        _media.Calls.Clear();
        using (var closed = await PostWithoutBodyAsync(admin, CloseUrl))
        {
            Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        }

        Assert.Equal(2, _media.Calls.Count(call => call.Kind == "delete"));
        var current = await ReadCurrentAsync(admin);
        Assert.False(current.GetProperty("channelOpen").GetBoolean());
        Assert.Equal(0, current.GetProperty("grantedParticipants").GetArrayLength());
        Assert.Equal(0, await CleanupJobCountAsync());
    }

    [Fact]
    public async Task Channel_Unavailable_ReturnsTurkishError_AndTrainingContinues()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-unavailable", UserRole.Participant);
        _media.Available = false;
        await StartSessionAsync(admin);

        using (var opened = await PostWithoutBodyAsync(admin, OpenUrl))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, opened.StatusCode);
            Assert.Contains("kullanılamıyor", await ReadTitleAsync(opened));
        }

        using (var token = await PostTokenAsync(admin, "main"))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, token.StatusCode);
            Assert.Contains("kullanılamıyor", await ReadTitleAsync(token));
        }

        var current = await ReadCurrentAsync(admin);
        Assert.False(current.GetProperty("channelOpen").GetBoolean());
        Assert.False(current.GetProperty("mediaAvailable").GetBoolean());

        using (var joined = await PostWithoutBodyAsync(participant, "/api/training/participation/join"))
        {
            Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        }

        using (var ended = await PostWithoutBodyAsync(admin, "/api/training/sessions/active/end"))
        {
            Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        }
    }

    [Fact]
    public async Task Tokens_IssueRoleScopedGrants_AndRefuseUnauthorizedOrUnjoined()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await UserIdAsync(admin);
        var (participant, _) = await CreateActiveUserAsync(admin, "media-token-participant", UserRole.Participant);
        var (other, _) = await CreateActiveUserAsync(admin, "media-token-other", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "media-token-viewer", UserRole.Viewer);
        await GrantConsentAsync(admin, "video");
        await GrantConsentAsync(admin, "audio");
        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);

        using (var trainerToken = await PostTokenAsync(admin, "main"))
        {
            Assert.Equal(HttpStatusCode.OK, trainerToken.StatusCode);
            var grant = _media.Grants.Last();
            Assert.Equal($"training-{sessionId}", grant.Room);
            Assert.Equal($"user-{adminId}", grant.Identity);
            Assert.True(grant.CanPublish);
            Assert.False(grant.CanSubscribe);
            Assert.Equal(["camera", "microphone"], grant.CanPublishSources);
            Assert.Equal(Now.AddSeconds(120), grant.ExpiresAtUtc);
        }

        using (var viewerToken = await PostTokenAsync(viewer, "main"))
        {
            Assert.Equal(HttpStatusCode.OK, viewerToken.StatusCode);
            var grant = _media.Grants.Last();
            Assert.False(grant.CanPublish);
            Assert.True(grant.CanSubscribe);
            Assert.Empty(grant.CanPublishSources);
        }

        using (var viewerFloor = await PostTokenAsync(viewer, "floor"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerFloor.StatusCode);
        }

        using (var unjoined = await PostTokenAsync(participant, "main"))
        {
            Assert.Equal(HttpStatusCode.Conflict, unjoined.StatusCode);
        }

        var participantId = await JoinAsync(participant);
        using (var participantMain = await PostTokenAsync(participant, "main"))
        {
            Assert.Equal(HttpStatusCode.OK, participantMain.StatusCode);
            var grant = _media.Grants.Last();
            Assert.Equal($"training-{sessionId}", grant.Room);
            Assert.False(grant.CanPublish);
            Assert.True(grant.CanSubscribe);
        }

        using (var notGranted = await PostTokenAsync(participant, "floor"))
        {
            Assert.Equal(HttpStatusCode.Conflict, notGranted.StatusCode);
            Assert.Contains("söz verilmemiş", await ReadTitleAsync(notGranted));
        }

        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);
        using (var missingConsent = await PostTokenAsync(participant, "floor"))
        {
            Assert.Equal(HttpStatusCode.Conflict, missingConsent.StatusCode);
            Assert.Contains("açık rıza", await ReadTitleAsync(missingConsent));
        }

        await GrantConsentAsync(participant, "video");
        using (var floorToken = await PostTokenAsync(participant, "floor"))
        {
            Assert.Equal(HttpStatusCode.OK, floorToken.StatusCode);
            var grant = _media.Grants.Last();
            Assert.StartsWith($"training-{sessionId}-floor-{participantId}-", grant.Room);
            Assert.Equal($"user-{participantId}", grant.Identity);
            Assert.True(grant.CanPublish);
            Assert.False(grant.CanSubscribe);
            Assert.Equal(["camera"], grant.CanPublishSources);
        }

        using (var otherFloor = await PostTokenAsync(participant, "floor", await UserIdAsync(other)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, otherFloor.StatusCode);
        }

        using (var trainerFloor = await PostTokenAsync(admin, "floor", participantId))
        {
            Assert.Equal(HttpStatusCode.OK, trainerFloor.StatusCode);
            var grant = _media.Grants.Last();
            Assert.StartsWith($"training-{sessionId}-floor-{participantId}-", grant.Room);
            Assert.Equal($"user-{await UserIdAsync(admin)}", grant.Identity);
            Assert.NotEqual($"user-{participantId}", grant.Identity);
            Assert.False(grant.CanPublish);
            Assert.True(grant.CanSubscribe);
            Assert.Empty(grant.CanPublishSources);
        }

        using (var missingTarget = await PostTokenAsync(admin, "floor"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missingTarget.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, CloseUrl)).StatusCode);
        using (var closedToken = await PostTokenAsync(admin, "main"))
        {
            Assert.Equal(HttpStatusCode.Conflict, closedToken.StatusCode);
        }
    }

    [Fact]
    public async Task Floor_RaiseGrantRevoke_AllowsMultiple_AndCleansOnLeaveCloseEnd()
    {
        var admin = await CreateAdminAtNowAsync();
        var (first, _) = await CreateActiveUserAsync(admin, "media-floor-first", UserRole.Participant);
        var (second, _) = await CreateActiveUserAsync(admin, "media-floor-second", UserRole.Participant);
        var firstId = await UserIdAsync(first);
        var secondId = await UserIdAsync(second);
        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        await JoinAsync(first);
        await JoinAsync(second);
        await RequestFloorAsync(first);
        await RequestFloorAsync(second);

        var pending = await ReadCurrentAsync(admin);
        Assert.Equal(2, pending.GetProperty("pendingRequests").GetArrayLength());

        using (var grant1 = await PostAsync(admin, GrantUrl, new { userId = firstId.ToString() }))
        {
            Assert.Equal(HttpStatusCode.OK, grant1.StatusCode);
        }

        using (var grant2 = await PostAsync(admin, GrantUrl, new { userId = secondId.ToString() }))
        {
            Assert.Equal(HttpStatusCode.OK, grant2.StatusCode);
        }

        Assert.Equal(2, (await ReadCurrentAsync(admin)).GetProperty("grantedParticipants").GetArrayLength());
        Assert.Equal("granted", (await ReadCurrentAsync(second)).GetProperty("floorStatus").GetString());
        Assert.Equal(2, (await AuditActionsAsync("training_floor_grant")).Count);

        _media.Calls.Clear();
        using (var revoke = await PostAsync(admin, RevokeUrl, new { userId = firstId.ToString() }))
        {
            Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        }

        Assert.Contains(_media.Calls, call => call.Kind == "remove" && call.Room.StartsWith($"training-{sessionId}-floor-{firstId}-"));
        Assert.Single(await AuditActionsAsync("training_floor_revoke"));
        Assert.Equal("none", (await ReadCurrentAsync(first)).GetProperty("floorStatus").GetString());
        Assert.Equal("granted", (await ReadCurrentAsync(second)).GetProperty("floorStatus").GetString());

        using (var withdraw = await PostWithoutBodyAsync(second, WithdrawUrl))
        {
            Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
        }

        Assert.Equal("none", (await ReadCurrentAsync(second)).GetProperty("floorStatus").GetString());

        // Yeniden söz isteyip alan katılımcı ayrılınca ana oda + floor temizliği kuyruğa girer.
        await RequestFloorAsync(second);
        await GrantFloorAsync(admin, second);
        _media.Calls.Clear();
        using (var leave = await PostWithoutBodyAsync(second, "/api/training/participation/leave"))
        {
            Assert.Equal(HttpStatusCode.OK, leave.StatusCode);
        }

        await WaitUntilAsync(() => _media.Calls.Any(call => call.Kind == "remove" && call.Room == $"training-{sessionId}") && _media.Calls.Any(call => call.Kind == "remove" && call.Room.StartsWith($"training-{sessionId}-floor-{secondId}-")));
        Assert.Equal(0, await CleanupJobCountAsync());

        // Kalan söz ilk katılımcı için tekrar verilir; oturum bitince silme işleri işlenir.
        await RequestFloorAsync(first);
        await GrantFloorAsync(admin, first);
        _media.Calls.Clear();
        using (var ended = await PostWithoutBodyAsync(admin, "/api/training/sessions/active/end"))
        {
            Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        }

        await WaitUntilAsync(() => _media.Calls.Any(call => call.Kind == "delete" && call.Room == $"training-{sessionId}"));
        Assert.Single(await AuditActionsAsync("training_media_channel_close"));
        Assert.Equal(0, await CleanupJobCountAsync());
    }

    [Fact]
    public async Task ConsentGate_BlocksWithoutConsent_AndWithdrawalCutsOpenMedia()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await UserIdAsync(admin);
        var (participant, _) = await CreateActiveUserAsync(admin, "media-consent-participant", UserRole.Participant);
        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);

        using (var blocked = await PostAsync(admin, ConsentCheckUrl, new { mediaType = "audio" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
            Assert.Contains("açık rıza", await ReadTitleAsync(blocked));
        }

        Assert.Single(await AuditActionsAsync("training_media_consent_blocked"));
        await GrantConsentAsync(admin, "video");
        using (var allowed = await PostAsync(admin, ConsentCheckUrl, new { mediaType = "video" }))
        {
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        _media.Calls.Clear();
        await WithdrawConsentAsync(admin, "video");
        await WaitUntilAsync(() => _media.Calls.Any(
            call => call.Kind == "update" && call.Room == $"training-{sessionId}" && call.Identity == $"user-{adminId}"
                && call.CanPublish == false));
        await WaitUntilAsync(async () => await CleanupJobCountAsync() == 0);

        var participantId = await JoinAsync(participant);
        await GrantConsentAsync(participant, "video");
        await GrantConsentAsync(participant, "audio");
        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);
        _media.Calls.Clear();
        await WithdrawConsentAsync(participant, "video");
        await WaitUntilAsync(() => _media.Calls.Any(
            call => call.Kind == "update"
                && call.Room.StartsWith($"training-{sessionId}-floor-{participantId}-")
                && call.CanPublish == true
                && call.Sources!.SequenceEqual(["microphone"])));
        await WaitUntilAsync(async () => await CleanupJobCountAsync() == 0);
        var floorUpdate = _media.Calls.Last(call => call.Kind == "update");
        Assert.StartsWith($"training-{sessionId}-floor-{participantId}-", floorUpdate.Room);

        _media.Calls.Clear();
        await WithdrawConsentAsync(participant, "audio");
        await WaitUntilAsync(() => _media.Calls.Any(
            call => call.Kind == "update"
                && call.Room.StartsWith($"training-{sessionId}-floor-{participantId}-")
                && call.CanPublish == false
                && call.Sources!.Count == 0));
        await WaitUntilAsync(async () => await CleanupJobCountAsync() == 0);
        var noSource = _media.Calls.Last(call => call.Kind == "update");
        Assert.False(noSource.CanPublish);
        Assert.Empty(noSource.Sources!);

        using (var denied = await PostTokenAsync(participant, "floor"))
        {
            Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
            Assert.Contains("açık rıza", await ReadTitleAsync(denied));
        }

        Assert.True((await AuditActionsAsync("training_media_consent_blocked")).Count >= 2);
    }

    [Fact]
    public async Task ConsentReGrant_AfterWithdrawal_IssuesFreshTokenForRemainingSources()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-regrant-participant", UserRole.Participant);
        await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        await JoinAsync(participant);
        await GrantConsentAsync(participant, "video");
        await GrantConsentAsync(participant, "audio");
        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);

        await WithdrawConsentAsync(participant, "video");
        using (var afterWithdraw = await PostTokenAsync(participant, "floor"))
        {
            Assert.Equal(HttpStatusCode.OK, afterWithdraw.StatusCode);
            Assert.Equal(["microphone"], _media.Grants.Last().CanPublishSources);
        }

        await GrantConsentAsync(participant, "video");
        using (var afterRegrant = await PostTokenAsync(participant, "floor"))
        {
            Assert.Equal(HttpStatusCode.OK, afterRegrant.StatusCode);
            Assert.Equal(["camera", "microphone"], _media.Grants.Last().CanPublishSources);
        }
    }

    [Fact]
    public async Task Cleanup_RequestDoesNotWaitForSlowLiveKit()
    {
        var admin = await CreateAdminAtNowAsync();
        var participant = await CreateActiveUserAsync(admin, "media-slow-participant", UserRole.Participant);
        await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        await JoinAsync(participant.Item1);
        _media.CallDelay = TimeSpan.FromSeconds(3);

        var started = DateTimeOffset.UtcNow;
        using (var left = await PostWithoutBodyAsync(participant.Item1, "/api/training/participation/leave"))
        {
            Assert.Equal(HttpStatusCode.OK, left.StatusCode);
        }

        var elapsed = DateTimeOffset.UtcNow - started;
        Assert.True(elapsed < TimeSpan.FromSeconds(1.5), $"Ayrılma isteği LiveKit temizliğini bekledi: {elapsed}");

        _media.CallDelay = TimeSpan.Zero;
        await WaitUntilAsync(async () => await CleanupJobCountAsync() == 0, 15_000);
    }

    [Fact]
    public async Task CleanupFailures_AreRetriedUntilLiveKitSucceeds()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-retry-participant", UserRole.Participant);
        await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        await JoinAsync(participant);
        await GrantConsentAsync(participant, "video");
        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);

        _media.FailUpdate = true;
        await WithdrawConsentAsync(participant, "video");
        await WaitUntilAsync(async () => await CleanupJobCountAsync() >= 1 && await MaxCleanupAttemptsAsync() >= 1);
        Assert.Contains(_media.Calls, call => call.Kind == "update");

        Assert.Equal(0, await ProcessCleanupAsync());
        Assert.True(await CleanupJobCountAsync() >= 1);

        _media.FailUpdate = false;
        Clock.Advance(TimeSpan.FromSeconds(1));
        await ProcessCleanupAsync();
        await WaitUntilAsync(async () => await CleanupJobCountAsync() == 0);
        Assert.True(_media.Calls.Count(call => call.Kind == "update" && call.CanPublish == false) >= 2);
    }

    [Fact]
    public async Task Cleanup_StaleGrantJob_DoesNotRemoveNewGrant()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-stale-participant", UserRole.Participant);
        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        var participantId = await JoinAsync(participant);
        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);

        _media.FailRemove = true;
        using (var revoked = await PostAsync(admin, RevokeUrl, new { userId = participantId.ToString() }))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, revoked.StatusCode);
        }

        // Fail-closed: revoke başarısızken floor kaydı korunur.
        Assert.Equal("granted", (await ReadCurrentAsync(participant)).GetProperty("floorStatus").GetString());

        // Eski grant için remove işi ve yeni bir Granted grant kaydı doğrudan eklenir.
        var oldGrant = Guid.CreateVersion7();
        var newGrant = Guid.CreateVersion7();
        await AddCleanupJobAsync(TrainingMediaCleanupJob.Create(
            sessionId,
            participantId,
            oldGrant,
            $"training-{sessionId}-floor-{participantId}-{oldGrant:N}",
            $"user-{participantId}",
            TrainingMediaCleanupJob.KindRemoveParticipant,
            Now));
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                UPDATE training_floor_participants
                SET state = 'Granted', grant_id = @grant, granted_at_utc = @now
                WHERE session_id = @session AND user_id = @user;
                """,
                connection);
            command.Parameters.AddWithValue("grant", newGrant);
            command.Parameters.AddWithValue("now", Now);
            command.Parameters.AddWithValue("session", sessionId);
            command.Parameters.AddWithValue("user", participantId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        _media.Calls.Clear();
        _media.FailRemove = false;
        await ProcessCleanupAsync();

        Assert.DoesNotContain(_media.Calls, call => call.Kind == "remove" && call.Room.Contains(newGrant.ToString("N")));
        Assert.Equal(0, await CleanupJobCountAsync());
    }

    [Fact]
    public async Task Cleanup_RemovalJob_AppliesWhenFloorRowIsGone()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-gone-participant", UserRole.Participant);
        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        var participantId = await JoinAsync(participant);
        await RequestFloorAsync(participant);
        await GrantFloorAsync(admin, participant);

        _media.FailRemove = true;
        using (var left = await PostWithoutBodyAsync(participant, "/api/training/participation/leave"))
        {
            Assert.Equal(HttpStatusCode.OK, left.StatusCode);
        }

        var current = await ReadCurrentAsync(admin);
        Assert.Equal(0, current.GetProperty("grantedParticipants").GetArrayLength());
        Assert.True(await CleanupJobCountAsync() >= 2);

        _media.Calls.Clear();
        _media.FailRemove = false;
        Clock.Advance(TimeSpan.FromSeconds(2));
        await ProcessCleanupAsync();
        Assert.Contains(_media.Calls, call => call.Kind == "remove" && call.Room == $"training-{sessionId}");
        Assert.Contains(_media.Calls, call => call.Kind == "remove" && call.Room.StartsWith($"training-{sessionId}-floor-{participantId}-"));
        Assert.Equal(0, await CleanupJobCountAsync());
    }

    [Fact]
    public async Task Leave_RemovesMainRoomParticipant_AndStaleJobDoesNotCutRejoin()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-leave-participant", UserRole.Participant);
        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        var participantId = await JoinAsync(participant);

        // Açık katılımı olan kullanıcı için bayat ana oda işi atlanır.
        await AddCleanupJobAsync(TrainingMediaCleanupJob.Create(
            sessionId,
            participantId,
            null,
            $"training-{sessionId}",
            $"user-{participantId}",
            TrainingMediaCleanupJob.KindRemoveParticipant,
            Now));
        _media.Calls.Clear();
        await ProcessCleanupAsync();
        Assert.DoesNotContain(_media.Calls, call => call.Kind == "remove" && call.Room == $"training-{sessionId}");
        Assert.Equal(0, await CleanupJobCountAsync());

        using (var left = await PostWithoutBodyAsync(participant, "/api/training/participation/leave"))
        {
            Assert.Equal(HttpStatusCode.OK, left.StatusCode);
        }

        await WaitUntilAsync(() => _media.Calls.Any(call => call.Kind == "remove" && call.Room == $"training-{sessionId}" && call.Identity == $"user-{participantId}"));
        Assert.Equal(0, await CleanupJobCountAsync());
    }

    [Fact]
    public async Task Mutations_RequireAuth_Csrf_AndRole()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-auth-participant", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "media-auth-viewer", UserRole.Viewer);
        var anonymous = await CreateClientAndWaitAsync();
        await StartSessionAsync(admin);

        foreach (var url in new[] { OpenUrl, CloseUrl, RequestUrl, WithdrawUrl, GrantUrl, RevokeUrl, ConsentCheckUrl, TokenUrl })
        {
            using var anon = await SignageApiFactory.SendJsonAsync(anonymous, HttpMethod.Post, url, new { }, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        }

        using (var noCsrf = await SignageApiFactory.SendJsonAsync(admin, HttpMethod.Post, OpenUrl, null, null))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        }

        using (var participantOpen = await PostWithoutBodyAsync(participant, OpenUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, participantOpen.StatusCode);
        }

        using (var adminRequest = await PostWithoutBodyAsync(admin, RequestUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, adminRequest.StatusCode);
        }

        using (var viewerRequest = await PostWithoutBodyAsync(viewer, RequestUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerRequest.StatusCode);
        }

        using (var badMediaType = await PostAsync(admin, ConsentCheckUrl, new { mediaType = "screen" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badMediaType.StatusCode);
        }

        using (var badTokenRoom = await PostTokenAsync(admin, "unknown"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badTokenRoom.StatusCode);
        }
    }

    [Fact]
    public async Task State_ShowsRoleScopedView_AndViewerSeesOnlyChannelState()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-state-participant", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "media-state-viewer", UserRole.Viewer);

        var empty = await ReadCurrentAsync(admin);
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("sessionId").ValueKind);
        Assert.False(empty.GetProperty("channelOpen").GetBoolean());

        var sessionId = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        await JoinAsync(participant);
        await RequestFloorAsync(participant);

        var trainer = await ReadCurrentAsync(admin);
        Assert.Equal(sessionId, trainer.GetProperty("sessionId").GetGuid());
        Assert.True(trainer.GetProperty("canManageChannel").GetBoolean());
        Assert.Equal(1, trainer.GetProperty("pendingRequests").GetArrayLength());
        Assert.Equal("Test Kullanıcı", trainer.GetProperty("pendingRequests")[0].GetProperty("displayName").GetString());

        var mine = await ReadCurrentAsync(participant);
        Assert.True(mine.GetProperty("isJoined").GetBoolean());
        Assert.Equal("pending", mine.GetProperty("floorStatus").GetString());
        Assert.Equal(0, mine.GetProperty("pendingRequests").GetArrayLength());

        var signage = await ReadCurrentAsync(viewer);
        Assert.True(signage.GetProperty("channelOpen").GetBoolean());
        Assert.False(signage.GetProperty("canManageChannel").GetBoolean());
        Assert.False(signage.GetProperty("isJoined").GetBoolean());
        Assert.Equal("none", signage.GetProperty("floorStatus").GetString());
        Assert.Equal(0, signage.GetProperty("pendingRequests").GetArrayLength());
        Assert.Equal(0, signage.GetProperty("grantedParticipants").GetArrayLength());

        using var screen = await viewer.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        using var screenDoc = await ReadJsonAsync(screen);
        var media = screenDoc.RootElement
            .GetProperty("broadcast")
            .GetProperty("training")
            .GetProperty("media");
        Assert.Equal("wss://livekit.test", media.GetProperty("url").GetString());
        Assert.Equal($"training-{sessionId}", media.GetProperty("room").GetString());
        Assert.StartsWith("fake-token-", media.GetProperty("token").GetString());
        var signGrant = Assert.Single(Factory.TrainingMediaServer!.Grants, grant => grant.DisplayName == "Signage");
        Assert.False(signGrant.CanPublish);
        Assert.True(signGrant.CanSubscribe);
        Assert.Empty(signGrant.CanPublishSources);
        Assert.Equal($"training-{sessionId}", signGrant.Room);

        using var participantScreen = await participant.GetAsync("/api/signage/screen");
        if (participantScreen.StatusCode == HttpStatusCode.OK)
        {
            using var participantDoc = await ReadJsonAsync(participantScreen);
            var participantJson = participantDoc.RootElement;
            if (participantJson.TryGetProperty("broadcast", out var participantBroadcast)
                && participantBroadcast.ValueKind == JsonValueKind.Object
                && participantBroadcast.TryGetProperty("training", out var participantTraining)
                && participantTraining.ValueKind == JsonValueKind.Object
                && participantTraining.TryGetProperty("media", out var participantMedia))
            {
                Assert.Equal(JsonValueKind.Null, participantMedia.ValueKind);
            }
        }
    }

    [Fact]
    public async Task ParticipantSelfMedia_FloorRequestAndFailedAuth_AreNotAudited()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-noaudit-participant", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "media-noaudit-viewer", UserRole.Viewer);
        await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await PostWithoutBodyAsync(admin, OpenUrl)).StatusCode);
        var before = await TotalAuditCountAsync();

        await JoinAsync(participant);
        await RequestFloorAsync(participant);
        using (var withdraw = await PostWithoutBodyAsync(participant, WithdrawUrl))
        {
            Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
        }

        using (var deniedOpen = await PostWithoutBodyAsync(participant, OpenUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, deniedOpen.StatusCode);
        }

        using (var deniedSelf = await PostWithoutBodyAsync(viewer, "/api/training/media/channel/close"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, deniedSelf.StatusCode);
        }

        Assert.Equal(before, await TotalAuditCountAsync());
    }

    [Fact]
    public async Task MediaChanged_SignalRBroadcast_ReachesAuthenticatedClients()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "media-hub-participant", UserRole.Participant);
        await Factory.WaitForIdentityReadyAsync();
        var handler = await CreateHubHandlerAsync("media-hub-participant");
        var changed = Channel.CreateUnbounded<bool>();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(HubUrl, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();
        connection.On("MediaChanged", () => changed.Writer.TryWrite(true));
        await connection.StartAsync();
        try
        {
            await StartSessionAsync(admin);
            using var opened = await PostWithoutBodyAsync(admin, OpenUrl);
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Assert.True(await changed.Reader.ReadAsync(timeout.Token));
        }
        finally
        {
            await connection.StopAsync();
        }

        _ = participant;
    }

    private async Task<CookieContainerHandler> CreateHubHandlerAsync(string username)
    {
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        var login = await SignageApiFactory.LoginAsync(client, username, "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return handler;
    }

    private async Task<long> TotalAuditCountAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM audit_logs", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, int timeoutMs = 5000)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.True(await condition());
    }
}
