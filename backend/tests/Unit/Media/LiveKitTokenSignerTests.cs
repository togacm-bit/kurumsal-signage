using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Infrastructure.Media;

namespace KurumsalSignage.UnitTests.Media;

public sealed class LiveKitTokenSignerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private static LiveKitMediaOptions Options() => new()
    {
        Url = "wss://livekit.factory.test",
        ApiKey = "devkey",
        ApiSecret = "test-secret-value",
        TokenTtlSeconds = 120,
        IsAvailable = true
    };

    private static (JsonElement Header, JsonElement Payload) Decode(string token)
    {
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        return (JsonDocument.Parse(Base64UrlDecode(parts[0])).RootElement.Clone(),
                JsonDocument.Parse(Base64UrlDecode(parts[1])).RootElement.Clone());
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }

    [Fact]
    public void Signer_IssuesMatrixGrants_WithHmacSignature_AndShortExpiry()
    {
        var signer = new LiveKitTokenSigner(Options());
        var expires = Now.AddSeconds(120);
        var trainer = signer.CreateAccessToken(new TrainingMediaTokenGrant(
            "training-session-1",
            "user-trainer",
            "Eğitmen",
            true,
            false,
            [TrainingMediaSources.Camera, TrainingMediaSources.Microphone],
            false,
            Now,
            expires));

        var (header, payload) = Decode(trainer);
        Assert.Equal("HS256", header.GetProperty("alg").GetString());
        Assert.Equal("JWT", header.GetProperty("typ").GetString());
        Assert.Equal("devkey", payload.GetProperty("iss").GetString());
        Assert.Equal("user-trainer", payload.GetProperty("sub").GetString());
        Assert.Equal("Eğitmen", payload.GetProperty("name").GetString());
        Assert.Equal(expires.ToUnixTimeSeconds(), payload.GetProperty("exp").GetInt64());
        Assert.True(payload.GetProperty("nbf").GetInt64() <= Now.ToUnixTimeSeconds());

        var video = payload.GetProperty("video");
        Assert.Equal("training-session-1", video.GetProperty("room").GetString());
        Assert.True(video.GetProperty("roomJoin").GetBoolean());
        Assert.True(video.GetProperty("canPublish").GetBoolean());
        Assert.False(video.GetProperty("canSubscribe").GetBoolean());
        Assert.False(video.GetProperty("canPublishData").GetBoolean());
        Assert.Equal(
            new[] { "camera", "microphone" },
            video.GetProperty("canPublishSources").EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray());

        // İmza gerçekten HMAC-SHA256 ile doğrulanır.
        var parts = trainer.Split('.');
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("test-secret-value"));
        var expected = hmac.ComputeHash(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
        var expectedPart = Convert.ToBase64String(expected).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expectedPart, parts[2]);

        var viewer = signer.CreateAccessToken(new TrainingMediaTokenGrant(
            "training-session-1", "user-viewer", "Ekran", false, true, [], false, Now, expires));
        var viewerVideo = Decode(viewer).Payload.GetProperty("video");
        Assert.False(viewerVideo.GetProperty("canPublish").GetBoolean());
        Assert.True(viewerVideo.GetProperty("canSubscribe").GetBoolean());
        Assert.False(viewerVideo.GetProperty("canPublishData").GetBoolean());
        Assert.False(viewerVideo.TryGetProperty("canPublishSources", out _));

        var admin = signer.CreateAdminToken(Now);
        var adminVideo = Decode(admin).Payload.GetProperty("video");
        Assert.True(adminVideo.GetProperty("roomAdmin").GetBoolean());
        Assert.Equal("server", Decode(admin).Payload.GetProperty("sub").GetString());
        Assert.Equal(Now.AddSeconds(LiveKitMediaOptions.DefaultTokenTtlSeconds).ToUnixTimeSeconds(), Decode(admin).Payload.GetProperty("exp").GetInt64());
    }
}
