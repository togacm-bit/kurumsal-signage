using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training;

/// <summary>Servis çağrısını yapan doğrulanmış kullanıcı (kimlik ve rol sunucu oturumundan gelir).</summary>
public sealed record TrainingActor(Guid UserId, string DisplayName, UserRole Role);

public sealed record TrainingEquipmentView(string Id, string Name);

/// <summary>Canlı katılımcı listesi satırı (ayrılmamış katılımcılar; süre alanı null).</summary>
public sealed record TrainingParticipantView(
    string DisplayName,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? LeftAtUtc,
    int? DurationSeconds);

public sealed record TrainingSessionView(
    Guid Id,
    string Title,
    string? Description,
    IReadOnlyList<TrainingEquipmentView> Equipment,
    DateTimeOffset StartedAtUtc,
    IReadOnlyList<TrainingParticipantView> Participants);

public sealed record TrainingSessionSummary(
    Guid Id,
    string Title,
    string? Description,
    IReadOnlyList<TrainingEquipmentView> Equipment,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    IReadOnlyList<TrainingParticipantView> Participants);

public sealed record TrainingCurrentResponse(
    TrainingSessionView? Active,
    TrainingSessionSummary? LastEnded);

public sealed record TrainingParticipantActiveSessionView(
    Guid Id,
    string Title,
    string? Description,
    IReadOnlyList<TrainingEquipmentView> Equipment,
    DateTimeOffset StartedAtUtc);

public sealed record TrainingMyParticipationView(
    Guid SessionId,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? LeftAtUtc,
    bool IsOpen);

public sealed record TrainingMyFinishedView(
    Guid SessionId,
    string Title,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? LeftAtUtc,
    int DurationSeconds);

public sealed record TrainingParticipantCurrentResponse(
    TrainingParticipantActiveSessionView? ActiveSession,
    TrainingMyParticipationView? MyParticipation,
    TrainingMyFinishedView? LastFinished);

/// <summary>SignalR <c>SessionChanged</c> olayının payload'ı; aktif oturum yoksa null yayınlanır.</summary>
public sealed record TrainingSessionSnapshot(
    Guid Id,
    string Title,
    string? Description,
    IReadOnlyList<string> EquipmentIds,
    DateTimeOffset StartedAtUtc);

public sealed record TrainingSessionInput(
    string? Title,
    string? Description,
    IReadOnlyList<string>? EquipmentIds);

public static class TrainingErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError TitleRequired() =>
        new("training_title_required", "Eğitim konusu zorunludur.");

    public static ServiceError TitleTooLong() =>
        new("training_title_too_long", $"Eğitim konusu en fazla {TrainingSession.TitleMaxLength} karakter olabilir.");

    public static ServiceError DescriptionTooLong() =>
        new("training_description_too_long", $"Açıklama en fazla {TrainingSession.DescriptionMaxLength} karakter olabilir.");

    public static ServiceError EquipmentRequired() =>
        new("training_equipment_required", "En az bir ekipman seçmelisiniz.");

    public static ServiceError EquipmentInvalid() =>
        new("training_equipment_invalid", "Geçersiz ekipman seçimi.");

    public static ServiceError AlreadyActive() =>
        new("already_active", "Zaten aktif bir eğitim oturumu var.");

    public static ServiceError NoActiveSession() =>
        new("session_not_found", "Aktif eğitim yok.");

    public static ServiceError AlreadyJoined() =>
        new("already_joined", "Bu oturuma zaten katıldınız.");

    public static ServiceError NotJoined() =>
        new("not_joined", "Bu oturuma katılmıyorsunuz.");

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
