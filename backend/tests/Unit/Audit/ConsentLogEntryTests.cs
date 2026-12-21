using System.Reflection;
using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.UnitTests.Audit;

public sealed class ConsentLogEntryTests
{
    [Fact]
    public void Create_NormalizesUtcAndRejectsInvalidValues()
    {
        var userId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 12, 21, 13, 15, 0, TimeSpan.FromHours(3));

        var entry = ConsentLogEntry.Create(
            userId,
            ConsentLogEntry.TypeAudio,
            ConsentLogEntry.EventGranted,
            "v1",
            occurredAt);

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(userId, entry.UserId);
        Assert.Equal("audio", entry.ConsentType);
        Assert.Equal("granted", entry.Event);
        Assert.Equal("v1", entry.TextVersion);
        Assert.Equal(TimeSpan.Zero, entry.OccurredAtUtc.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 10, 15, 0, TimeSpan.Zero), entry.OccurredAtUtc);

        // Dar alan kümesi: IP, cihaz/tarayıcı veya serbest metin alanı yoktur.
        var properties = typeof(ConsentLogEntry)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "ConsentType", "Event", "Id", "OccurredAtUtc", "TextVersion", "UserId" },
            properties);

        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            Guid.Empty, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventGranted, "v1", occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId, null!, ConsentLogEntry.EventGranted, "v1", occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId, "unknown", ConsentLogEntry.EventGranted, "v1", occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId, ConsentLogEntry.TypeVideo, null!, "v1", occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId, ConsentLogEntry.TypeVideo, "unknown", "v1", occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId, ConsentLogEntry.TypeVideo, ConsentLogEntry.EventWithdrawn, null!, occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId, ConsentLogEntry.TypeVideo, ConsentLogEntry.EventWithdrawn, "   ", occurredAt));
        Assert.Throws<ArgumentException>(() => ConsentLogEntry.Create(
            userId,
            ConsentLogEntry.TypeVideo,
            ConsentLogEntry.EventWithdrawn,
            new string('v', ConsentLogEntry.MaxTextVersionLength + 1),
            occurredAt));
    }
}
