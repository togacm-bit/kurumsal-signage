using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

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

    public LiveKitAdminClient(
        HttpClient http,
        LiveKitMediaOptions options,
        LiveKitTokenSigner signer,
        TimeProvider clock)
    {
        _http = http;
        _options = options;
        _signer = signer;
        _clock = clock;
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
            return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }
}
