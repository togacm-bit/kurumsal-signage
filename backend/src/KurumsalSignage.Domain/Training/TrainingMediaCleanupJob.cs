namespace KurumsalSignage.Domain.Training;

/// <summary>
/// Canlı eğitim medyası için kalıcı LiveKit temizlik outbox satırı (spec 0035). Durum değişimiyle
/// aynı kayıtta yazılır; worker başarısız işleri LiveKit erişilebilir olana kadar yeniden dener.
/// </summary>
public sealed class TrainingMediaCleanupJob
{
    public const int RoomNameMaxLength = 200;
    public const int IdentityMaxLength = 128;
    public const int KindMaxLength = 32;

    public const string KindRevokePublish = "revoke_publish";
    public const string KindRemoveParticipant = "remove_participant";
    public const string KindDeleteRoom = "delete_room";

    private TrainingMediaCleanupJob()
    {
    }

    private TrainingMediaCleanupJob(
        Guid sessionId,
        Guid? userId,
        Guid? grantId,
        string roomName,
        string? identity,
        string kind,
        DateTimeOffset createdAtUtc)
    {
        Id = Guid.CreateVersion7();
        SessionId = sessionId;
        UserId = userId;
        GrantId = grantId;
        RoomName = roomName;
        Identity = identity;
        Kind = kind;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public Guid SessionId { get; private set; }

    public Guid? UserId { get; private set; }

    public Guid? GrantId { get; private set; }

    public string RoomName { get; private set; } = string.Empty;

    public string? Identity { get; private set; }

    public string Kind { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public int Attempts { get; private set; }

    public static TrainingMediaCleanupJob Create(
        Guid sessionId,
        Guid? userId,
        Guid? grantId,
        string roomName,
        string? identity,
        string kind,
        DateTimeOffset createdAtUtc)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Oturum kimliği gerekli.", nameof(sessionId));
        }

        if (string.IsNullOrWhiteSpace(roomName) || roomName.Length > RoomNameMaxLength)
        {
            throw new ArgumentException($"Oda adı 1 ile {RoomNameMaxLength} karakter arasında olmalıdır.", nameof(roomName));
        }

        if (identity is not null && (string.IsNullOrWhiteSpace(identity) || identity.Length > IdentityMaxLength))
        {
            throw new ArgumentException($"Kimlik en fazla {IdentityMaxLength} karakter olabilir.", nameof(identity));
        }

        if (kind is not (KindRevokePublish or KindRemoveParticipant or KindDeleteRoom))
        {
            throw new ArgumentException($"Geçersiz temizlik işi türü: '{kind}'.", nameof(kind));
        }

        if (kind == KindRemoveParticipant && string.IsNullOrWhiteSpace(identity))
        {
            throw new ArgumentException("Katılımcı kaldırma işi kimlik gerektirir.", nameof(identity));
        }

        return new TrainingMediaCleanupJob(sessionId, userId, grantId, roomName, identity, kind, createdAtUtc);
    }

    public void IncrementAttempts() => Attempts += 1;

    /// <summary>
    /// Başarısız denemelerden sonra üstel benzeri artan yeniden deneme aralığı (1→2→5→30 sn tavan)
    /// oluşma zamanına göre hesaplanır; ek kolon gerektirmeden kalıcıdır.
    /// </summary>
    public DateTimeOffset NextAttemptAtUtc
    {
        get
        {
            if (Attempts <= 0)
            {
                return CreatedAtUtc;
            }

            var seconds = 0;
            for (var attempt = 1; attempt <= Attempts; attempt += 1)
            {
                seconds += attempt switch
                {
                    1 => 1,
                    2 => 2,
                    3 => 5,
                    _ => 30
                };
            }

            return CreatedAtUtc.AddSeconds(seconds);
        }
    }

    public bool IsDue(DateTimeOffset nowUtc) => nowUtc.ToUniversalTime() >= NextAttemptAtUtc;
}
