namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Bir iş kazası kaydı — append-only: hiçbir rol silemez veya düzenleyemez (spec 0003 R-3).
/// </summary>
public sealed class AccidentRecord
{
    public const int DescriptionMaxLength = 512;

    private AccidentRecord()
    {
    }

    private AccidentRecord(
        Guid id,
        DateOnly date,
        string? description,
        DateTimeOffset recordedAtUtc)
    {
        Id = id;
        Date = date;
        Description = description;
        RecordedAtUtc = recordedAtUtc;
    }

    public Guid Id { get; private set; }

    /// <summary>Kazanın gerçekleştiği takvim günü (yerel fabrika takvimi, Europe/Istanbul).</summary>
    public DateOnly Date { get; private set; }

    public string? Description { get; private set; }

    public DateTimeOffset RecordedAtUtc { get; private set; }

    public static AccidentRecord Create(
        Guid id,
        DateOnly date,
        string? description,
        DateTimeOffset recordedAtUtc)
    {
        if (description is not null && description.Length > DescriptionMaxLength)
        {
            throw new ArgumentException($"Açıklama en fazla {DescriptionMaxLength} karakter olabilir.", nameof(description));
        }

        return new AccidentRecord(id, date, description, recordedAtUtc);
    }
}
