namespace KurumsalSignage.Domain.Training;

public enum TrainingFloorState
{
    Pending,
    Granted
}

/// <summary>
/// Bir katılımcının canlı eğitim medya kanalındaki söz isteği/söz verilmesi (spec 0035 R-3).
/// Her söz vermede yeni <see cref="GrantId"/> üretilir; LiveKit floor odası bu nesille adlandırılır
/// ve eski temizlik işleri yeni grant'i kesemez.
/// </summary>
public sealed class TrainingFloorParticipant
{
    public const int DisplayNameMaxLength = 128;

    private TrainingFloorParticipant()
    {
    }

    private TrainingFloorParticipant(Guid sessionId, Guid userId, string displayName, DateTimeOffset requestedAtUtc)
    {
        SessionId = sessionId;
        UserId = userId;
        DisplayName = displayName;
        State = TrainingFloorState.Pending;
        RequestedAtUtc = requestedAtUtc.ToUniversalTime();
    }

    public Guid SessionId { get; private set; }

    public Guid UserId { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    public TrainingFloorState State { get; private set; }

    public Guid? GrantId { get; private set; }

    public DateTimeOffset RequestedAtUtc { get; private set; }

    public DateTimeOffset? GrantedAtUtc { get; private set; }

    public bool IsGranted => State == TrainingFloorState.Granted && GrantId is not null;

    public static TrainingFloorParticipant Request(
        Guid sessionId,
        Guid userId,
        string displayName,
        DateTimeOffset requestedAtUtc)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Oturum kimliği gerekli.", nameof(sessionId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği gerekli.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > DisplayNameMaxLength)
        {
            throw new ArgumentException($"Görünen ad 1 ile {DisplayNameMaxLength} karakter arasında olmalıdır.", nameof(displayName));
        }

        return new TrainingFloorParticipant(sessionId, userId, displayName, requestedAtUtc);
    }

    public void Grant(DateTimeOffset grantedAtUtc)
    {
        if (State == TrainingFloorState.Granted)
        {
            throw new InvalidOperationException("Bu katılımcıya zaten söz verilmiş.");
        }

        var utc = grantedAtUtc.ToUniversalTime();
        if (utc < RequestedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(grantedAtUtc), "Söz verme zamanı istek zamanından önce olamaz.");
        }

        State = TrainingFloorState.Granted;
        GrantId = Guid.CreateVersion7();
        GrantedAtUtc = utc;
    }
}
