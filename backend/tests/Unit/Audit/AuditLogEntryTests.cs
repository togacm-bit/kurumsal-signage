using System.Reflection;
using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.UnitTests.Audit;

public sealed class AuditLogEntryTests
{
    [Fact]
    public void Create_ValidatesFieldsAndCarriesNoAnswerContent()
    {
        var actorId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 12, 18, 10, 15, 0, TimeSpan.FromHours(3));

        var entry = AuditLogEntry.Create(
            actorId,
            AuditLogEntry.QuizReportView,
            AuditLogEntry.QuizReportEntityType,
            sessionId,
            occurredAt);

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(actorId, entry.ActorUserId);
        Assert.Equal("quiz_report_view", entry.Action);
        Assert.Equal("QuizLiveSession", entry.EntityType);
        Assert.Equal(sessionId, entry.EntityId);
        Assert.Equal(TimeSpan.Zero, entry.OccurredAtUtc.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 7, 15, 0, TimeSpan.Zero), entry.OccurredAtUtc);
        Assert.Equal("quiz_report_export", AuditLogEntry.QuizReportExport);

        var properties = typeof(AuditLogEntry)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "Action", "ActorUserId", "EntityId", "EntityType", "Id", "OccurredAtUtc" },
            properties);
        Assert.DoesNotContain(properties, name =>
            name.Contains("Answer", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Option", StringComparison.OrdinalIgnoreCase)
            || name.Contains("DisplayName", StringComparison.OrdinalIgnoreCase));

        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            Guid.Empty, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, sessionId, occurredAt));
        Assert.Throws<ArgumentNullException>(() => AuditLogEntry.Create(
            actorId, null!, AuditLogEntry.QuizReportEntityType, sessionId, occurredAt));
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            actorId, "   ", AuditLogEntry.QuizReportEntityType, sessionId, occurredAt));
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            actorId, new string('a', AuditLogEntry.MaxActionLength + 1), AuditLogEntry.QuizReportEntityType, sessionId, occurredAt));
        Assert.Throws<ArgumentNullException>(() => AuditLogEntry.Create(
            actorId, AuditLogEntry.QuizReportView, null!, sessionId, occurredAt));
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            actorId, AuditLogEntry.QuizReportView, new string('b', AuditLogEntry.MaxEntityTypeLength + 1), sessionId, occurredAt));
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            actorId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Guid.Empty, occurredAt));
    }
}
