using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.Infrastructure.Media;

/// <summary>
/// LiveKit RoomService (Twirp) istemcisi (spec 0035): yalnız oda/katılımcı izin ve temizlik
/// çağrıları yapar; kısa timeout'ludur, hata durumunda false döner ve outbox yeniden dener.
/// </summary>
public sealed class LiveKitAdminClient
{
    private readonly HttpClient _http;
    private readonly LiveKitMediaOptions _options;
    private readonly LiveKitTokenSigner _signer;
    private readonly TimeProvider _clock;
    private readonly ILogger<LiveKitAdminClient>? _logger;

    public LiveKitAdminClient(
        HttpClient http,
        LiveKitMediaOptions options,
        LiveKitTokenSigner signer,
        TimeProvider clock,
        ILogger<LiveKitAdminClient>? logger = null)
    {
        _http = http;
        _options = options;
        _signer = signer;
        _clock = clock;
        _logger = logger;
    }

    public Task<bool> UpdateParticipantAsync(
        string room,
        string identity,
        bool canPublish,
        bool canSubscribe,
        IReadOnlyList<string> canPublishSources,
        CancellationToken cancellationToken) =>
        SendAsync(
            "UpdateParticipant",
            new
            {
                room,
                identity,
                permission = new
                {
                    canSubscribe,
                    canPublish,
                    canPublishData = false,
                    canPublishSources
                }
            },
            cancellationToken);

    public Task<bool> RemoveParticipantAsync(
        string room,
        string identity,
        CancellationToken cancellationToken) =>
        SendAsync("RemoveParticipant", new { room, identity }, cancellationToken);

    public Task<bool> DeleteRoomAsync(string room, CancellationToken cancellationToken) =>
        SendAsync("DeleteRoom", new { room }, cancellationToken);

    private async Task<bool> SendAsync(string method, object body, CancellationToken cancellationToken)
    {
        if (!_options.IsAvailable)
        {
            return false;
        }

        if (!Uri.TryCreate(_options.Url, UriKind.Absolute, out var liveKitUri))
        {
            return false;
        }

        var scheme = liveKitUri.Scheme == "wss" ? "https" : "http";
        var baseUri = new UriBuilder(liveKitUri) { Scheme = scheme }.Uri;
        var uri = new Uri(baseUri, $"/twirp/livekit.RoomService/{method}");

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            _signer.CreateAdminToken(_clock.GetUtcNow()));

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            {
                return true;
            }

            var status = (int)response.StatusCode;
            if (status is >= 400 and < 500)
            {
                _logger?.LogDebug(
                    "LiveKit {Method} isteği {Status} ile reddedildi; temizlik yeniden denenecek.",
                    method,
                    status);
            }
            else
            {
                _logger?.LogWarning(
                    "LiveKit {Method} isteği {Status} ile başarısız oldu; temizlik yeniden denenecek.",
                    method,
                    status);
            }

            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger?.LogWarning("LiveKit {Method} isteği zaman aşımına uğradı; temizlik yeniden denenecek.", method);
            return false;
        }
        catch (HttpRequestException exception)
        {
            _logger?.LogWarning(
                exception,
                "LiveKit {Method} isteğine ulaşılamadı; temizlik yeniden denenecek.",
                method);
            return false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(
                exception,
                "LiveKit {Method} isteği beklenmeyen bir hatayla sonuçlandı; temizlik yeniden denenecek.",
                method);
            return false;
        }
    }
}
