namespace KurumsalSignage.Domain.Training;

/// <summary>
/// Canlı eğitim oturumu (spec 0009 R-1, R-2, R-5, R-6). Aynı anda en fazla bir aktif oturum
/// bulunur; kalıcılık katmanı bunu koşullu benzersiz indeksle garanti eder. Aktif oturumun
/// konusu, açıklaması ve ekipmanları değiştirilemez; oturum yalnız eğitmen tarafından bitirilir.
/// </summary>
public sealed class TrainingSession
{
    public const int TitleMaxLength = 120;
    public const int DescriptionMaxLength = 500;
    public const int EquipmentIdMaxLength = 64;

    private readonly List<TrainingSessionEquipment> _equipment = [];

    private TrainingSession()
    {
    }

    private TrainingSession(
        Guid id,
        string title,
        string? description,
        IEnumerable<string> equipmentIds,
        DateTimeOffset startedAtUtc)
    {
        Id = id;
        Title = title;
        Description = description;
        StartedAtUtc = startedAtUtc;
        foreach (var equipmentId in equipmentIds)
        {
            _equipment.Add(new TrainingSessionEquipment(id, equipmentId));
        }
    }

    public Guid Id { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public DateTimeOffset StartedAtUtc { get; private set; }

    public DateTimeOffset? EndedAtUtc { get; private set; }

    public IReadOnlyList<TrainingSessionEquipment> Equipment => _equipment;

    public IReadOnlyList<string> EquipmentIds => _equipment.Select(entry => entry.EquipmentId).ToList();

    public bool IsActive => EndedAtUtc is null;

    public static TrainingSession Start(
        string title,
        string? description,
        IEnumerable<string> equipmentIds,
        DateTimeOffset startedAtUtc)
    {
        if (title is null)
        {
            throw new ArgumentNullException(nameof(title));
        }

        if (title.Length is 0 or > TitleMaxLength)
        {
            throw new ArgumentException($"Eğitim konusu 1 ile {TitleMaxLength} karakter arasında olmalıdır.", nameof(title));
        }

        if (description is not null && description.Length > DescriptionMaxLength)
        {
            throw new ArgumentException($"Açıklama en fazla {DescriptionMaxLength} karakter olabilir.", nameof(description));
        }

        if (equipmentIds is null)
        {
            throw new ArgumentNullException(nameof(equipmentIds));
        }

        var selected = equipmentIds.ToList();
        if (selected.Count == 0)
        {
            throw new ArgumentException("En az bir ekipman seçilmelidir.", nameof(equipmentIds));
        }

        if (selected.Any(id => string.IsNullOrWhiteSpace(id)
                || id.Length > EquipmentIdMaxLength
                || !TrainingEquipmentCatalog.IsKnown(id)))
        {
            throw new ArgumentException("Ekipman kataloğunda tanımlı olmayan bir ekipman seçildi.", nameof(equipmentIds));
        }

        if (selected.Distinct(StringComparer.Ordinal).Count() != selected.Count)
        {
            throw new ArgumentException("Ekipmanlar benzersiz olmalıdır.", nameof(equipmentIds));
        }

        return new TrainingSession(
            Guid.CreateVersion7(),
            title,
            string.IsNullOrEmpty(description) ? null : description,
            selected,
            startedAtUtc.ToUniversalTime());
    }

    public void End(DateTimeOffset endedAtUtc)
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Oturum zaten bitmiş.");
        }

        var utc = endedAtUtc.ToUniversalTime();
        if (utc < StartedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(endedAtUtc), "Bitiş zamanı başlangıçtan önce olamaz.");
        }

        EndedAtUtc = utc;
    }
}

/// <summary>Oturum ile seçilen katalog ekipmanı arasındaki eşleşme satırı (tablo: training_session_equipment).</summary>
public sealed class TrainingSessionEquipment
{
    private TrainingSessionEquipment()
    {
    }

    internal TrainingSessionEquipment(Guid sessionId, string equipmentId)
    {
        SessionId = sessionId;
        EquipmentId = equipmentId;
    }

    public Guid SessionId { get; private set; }

    public string EquipmentId { get; private set; } = string.Empty;
}

/// <summary>
/// Bir kullanıcının bir eğitim oturumuna katılım kaydı (spec 0009 R-3, R-5, R-9). Katılım ve
/// ayrılma zamanları UTC olarak saklanır; kullanıcı oturuma yalnız bir kez katılabilir.
/// </summary>
public sealed class TrainingParticipation
{
    public const int DisplayNameMaxLength = 128;

    private TrainingParticipation()
    {
    }

    private TrainingParticipation(
        Guid id,
        Guid sessionId,
        Guid userId,
        string displayName,
        DateTimeOffset joinedAtUtc)
    {
        Id = id;
        SessionId = sessionId;
        UserId = userId;
        DisplayName = displayName;
        JoinedAtUtc = joinedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid SessionId { get; private set; }

    public Guid UserId { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    public DateTimeOffset JoinedAtUtc { get; private set; }

    public DateTimeOffset? LeftAtUtc { get; private set; }

    public bool IsOpen => LeftAtUtc is null;

    public static TrainingParticipation Create(
        Guid sessionId,
        Guid userId,
        string displayName,
        DateTimeOffset joinedAtUtc)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Oturum kimliği gerekli.", nameof(sessionId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği gerekli.", nameof(userId));
        }

        if (displayName is null)
        {
            throw new ArgumentNullException(nameof(displayName));
        }

        if (displayName.Length is 0 or > DisplayNameMaxLength)
        {
            throw new ArgumentException($"Görünen ad 1 ile {DisplayNameMaxLength} karakter arasında olmalıdır.", nameof(displayName));
        }

        return new TrainingParticipation(
            Guid.CreateVersion7(),
            sessionId,
            userId,
            displayName,
            joinedAtUtc.ToUniversalTime());
    }

    /// <summary>Katılımcının kendi isteğiyle ayrılması.</summary>
    public void Leave(DateTimeOffset leftAtUtc)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("Katılım zaten kapatılmış.");
        }

        var utc = leftAtUtc.ToUniversalTime();
        if (utc < JoinedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(leftAtUtc), "Ayrılma zamanı katılım zamanından önce olamaz.");
        }

        LeftAtUtc = utc;
    }

    /// <summary>Oturum bitirildiğinde açık katılımı bitiş anıyla kapatır; kapalıysa dokunmaz.</summary>
    public void Close(DateTimeOffset endedAtUtc)
    {
        if (IsOpen)
        {
            Leave(endedAtUtc);
        }
    }

    /// <summary>Toplam katılım süresi tam saniyeye aşağı yuvarlanır; açık katılımda şu ana kadar.</summary>
    public int DurationSeconds(DateTimeOffset nowUtc)
    {
        var end = LeftAtUtc ?? nowUtc.ToUniversalTime();
        var seconds = (end - JoinedAtUtc).TotalSeconds;
        return seconds <= 0 ? 0 : (int)Math.Floor(seconds);
    }
}
