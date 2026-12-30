using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Application.Training;

namespace KurumsalSignage.Infrastructure.Media;

/// <summary>
/// LiveKit erişim jetonlarını (HS256 JWT) yeni NuGet paketi olmadan üretir (spec 0035, ADR 0002).
/// </summary>
public sealed class LiveKitTokenSigner
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly LiveKitMediaOptions _options;

    public LiveKitTokenSigner(LiveKitMediaOptions options) => _options = options;

    public string CreateAccessToken(TrainingMediaTokenGrant grant)
    {
        var video = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (grant.RoomAdmin)
        {
            video["roomAdmin"] = true;
        }
        else
        {
            video["room"] = grant.Room;
            video["roomJoin"] = true;
            video["canPublish"] = grant.CanPublish;
            video["canSubscribe"] = grant.CanSubscribe;
            video["canPublishData"] = false;
            if (grant.CanPublishSources.Count > 0)
            {
                video["canPublishSources"] = grant.CanPublishSources;
            }
        }

        var payload = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["iss"] = _options.ApiKey,
            ["sub"] = grant.Identity,
            ["name"] = grant.DisplayName,
            ["nbf"] = ToUnixSeconds(grant.IssuedAtUtc.AddSeconds(-5)),
            ["exp"] = ToUnixSeconds(grant.ExpiresAtUtc),
            ["video"] = video
        };
        return Sign(payload);
    }

    public string CreateAdminToken(DateTimeOffset now)
    {
        var issued = now.ToUniversalTime();
        var payload = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["iss"] = _options.ApiKey,
            ["sub"] = "server",
            ["nbf"] = ToUnixSeconds(issued.AddSeconds(-5)),
            ["exp"] = ToUnixSeconds(issued.AddSeconds(LiveKitMediaOptions.DefaultTokenTtlSeconds)),
            ["video"] = new Dictionary<string, object?>(StringComparer.Ordinal) { ["roomAdmin"] = true }
        };
        return Sign(payload);
    }

    private string Sign(IReadOnlyDictionary<string, object?> payload)
    {
        var header = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["alg"] = "HS256",
            ["typ"] = "JWT"
        };
        var headerPart = Base64Url(JsonSerializer.SerializeToUtf8Bytes(header, JsonOptions));
        var payloadPart = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions));
        var signingInput = $"{headerPart}.{payloadPart}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_options.ApiSecret));
        var signature = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(signingInput)));
        return $"{signingInput}.{signature}";
    }

    private static long ToUnixSeconds(DateTimeOffset value) => value.ToUniversalTime().ToUnixTimeSeconds();

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
