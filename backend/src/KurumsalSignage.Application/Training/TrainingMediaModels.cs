using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training;

public static class TrainingMediaRooms
{
    public static string Main(Guid sessionId) => $"training-{sessionId}";

    public static string Floor(Guid sessionId, Guid userId, Guid grantId) =>
        $"training-{sessionId}-floor-{userId}-{grantId:N}";

    public static string Identity(Guid userId) => $"user-{userId}";
}

public static class TrainingMediaSources
{
    public const string Camera = "camera";
    public const string Microphone = "microphone";
}

public static class TrainingMediaKinds
{
    public const string None = "none";
    public const string Pending = "pending";
    public const string Granted = "granted";
}

public sealed record TrainingMediaPersonView(Guid UserId, string DisplayName);

public sealed record TrainingMediaConsentView(bool Audio, bool Video);

public sealed record TrainingMediaCurrentView(
    Guid? SessionId,
    bool ChannelOpen,
    bool MediaAvailable,
    bool CanManageChannel,
    bool IsJoined,
    string FloorStatus,
    IReadOnlyList<TrainingMediaPersonView> PendingRequests,
    IReadOnlyList<TrainingMediaPersonView> GrantedParticipants,
    TrainingMediaConsentView Consents);

public sealed record TrainingMediaTokenRequest(string? Room, string? ParticipantUserId);

public sealed record TrainingMediaTokenView(
    string Url,
    string Room,
    string Token,
    DateTimeOffset ExpiresAtUtc);

public sealed record TrainingMediaTokenGrant(
    string Room,
    string Identity,
    string DisplayName,
    bool CanPublish,
    bool CanSubscribe,
    IReadOnlyList<string> CanPublishSources,
    bool RoomAdmin,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc);

public sealed record TrainingMediaToken(string Token, DateTimeOffset ExpiresAtUtc);

public static class TrainingMediaErrors
{
    public static ServiceError Forbidden() => new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError MediaUnavailable() =>
        new("media_unavailable", "Medya hizmeti şu an kullanılamıyor. Lütfen daha sonra tekrar deneyin.");

    public static ServiceError ConsentRequired() =>
        new("media_consent_required", "Bu medya türü için açık rıza gerekli. Açık Rıza ekranından izin verin.");

    public static ServiceError ChannelClosed() =>
        new("media_channel_closed", "Medya kanalı kapalı.");

    public static ServiceError FloorRequestNotFound() =>
        new("floor_request_not_found", "Bekleyen söz isteği bulunamadı.");

    public static ServiceError FloorNotGranted() =>
        new("floor_not_granted", "Bu katılımcıya söz verilmemiş.");

    public static ServiceError InvalidRequest() =>
        new("invalid_request", "Geçersiz istek.");

    public static ServiceError InvalidMediaType() =>
        new("invalid_request", "Geçersiz medya türü.");

    public static ServiceError InvalidRoom() =>
        new("invalid_request", "Geçersiz medya odası.");

    public static ServiceError NoActiveSession() =>
        new("session_not_found", "Aktif eğitim yok.");

    public static ServiceError NotJoined() =>
        new("not_joined", "Bu oturuma katılmıyorsunuz.");

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
