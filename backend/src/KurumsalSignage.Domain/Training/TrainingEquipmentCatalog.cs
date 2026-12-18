namespace KurumsalSignage.Domain.Training;

/// <summary>Eğitim oturumlarında seçilebilen sabit ekipman kataloğu kaydı (spec 0009 R-1).</summary>
public sealed record TrainingEquipment(string Id, string Name);

/// <summary>
/// Sistemde tanımlı sabit ekipman kataloğu (spec 0009 R-1, Constraints). Kullanıcı tarafından
/// yönetilmez; oturumlar yalnız bu katalogdaki kimlikleri kabul eder.
/// </summary>
public static class TrainingEquipmentCatalog
{
    public static IReadOnlyList<TrainingEquipment> All { get; } =
    [
        new("fire-extinguisher", "Yangın söndürücü"),
        new("forklift", "Forklift"),
        new("electrical-panel", "Elektrik panosu"),
        new("ppe", "Kişisel koruyucu donanım (KKD)"),
        new("first-aid", "İlk yardım çantası"),
        new("working-at-height", "Yüksekte çalışma"),
        new("chemical-storage", "Kimyasal depolama"),
        new("hand-tools", "El aletleri"),
        new("pressure-vessels", "Basınçlı kaplar"),
        new("emergency-exit", "Acil çıkış ve tahliye")
    ];

    private static readonly Dictionary<string, TrainingEquipment> ById =
        All.ToDictionary(equipment => equipment.Id, StringComparer.Ordinal);

    public static bool IsKnown(string? id) => id is not null && ById.ContainsKey(id);

    public static TrainingEquipment? Find(string? id) =>
        id is not null && ById.TryGetValue(id, out var equipment) ? equipment : null;
}
