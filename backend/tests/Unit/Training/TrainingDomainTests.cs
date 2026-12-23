using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.UnitTests.Training;

public sealed class TrainingDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Catalog_ContainsTenFixedKnownEquipment()
    {
        Assert.Equal(10, TrainingEquipmentCatalog.All.Count);
        Assert.Equal(10, TrainingEquipmentCatalog.All.Select(equipment => equipment.Id).Distinct().Count());

        foreach (var (id, expectedName) in new[]
                 {
                     ("fire-extinguisher", "Yangın söndürücü"),
                     ("forklift", "Forklift"),
                     ("electrical-panel", "Elektrik panosu"),
                     ("ppe", "Kişisel koruyucu donanım (KKD)"),
                     ("first-aid", "İlk yardım çantası"),
                     ("working-at-height", "Yüksekte çalışma"),
                     ("chemical-storage", "Kimyasal depolama"),
                     ("hand-tools", "El aletleri"),
                     ("pressure-vessels", "Basınçlı kaplar"),
                     ("emergency-exit", "Acil çıkış ve tahliye")
                 })
        {
            Assert.True(TrainingEquipmentCatalog.IsKnown(id));
            Assert.Equal(expectedName, TrainingEquipmentCatalog.Find(id)?.Name);
        }

        Assert.False(TrainingEquipmentCatalog.IsKnown("unknown"));
        Assert.False(TrainingEquipmentCatalog.IsKnown(string.Empty));
        Assert.False(TrainingEquipmentCatalog.IsKnown(null));
        Assert.Null(TrainingEquipmentCatalog.Find("unknown"));
    }

    [Fact]
    public void Session_ValidatesFieldsAndEquipmentInvariants()
    {
        var session = TrainingSession.Start(
            new string('K', TrainingSession.TitleMaxLength),
            new string('A', TrainingSession.DescriptionMaxLength),
            ["fire-extinguisher", "ppe"],
            Now);
        Assert.Equal(TrainingSession.TitleMaxLength, session.Title.Length);
        Assert.Equal(TrainingSession.DescriptionMaxLength, session.Description!.Length);
        Assert.Equal(["fire-extinguisher", "ppe"], session.EquipmentIds);
        Assert.Equal(2, session.Equipment.Count);
        Assert.True(session.IsActive);
        Assert.Null(session.EndedAtUtc);
        Assert.NotEqual(Guid.Empty, session.Id);

        // Opsiyonel açıklama boş/nul olabilir.
        Assert.Null(TrainingSession.Start("Konu", null, ["forklift"], Now).Description);
        Assert.Null(TrainingSession.Start("Konu", string.Empty, ["forklift"], Now).Description);

        Assert.Throws<ArgumentException>(() => TrainingSession.Start(string.Empty, null, ["forklift"], Now));
        Assert.Throws<ArgumentException>(() =>
            TrainingSession.Start(new string('K', TrainingSession.TitleMaxLength + 1), null, ["forklift"], Now));
        Assert.Throws<ArgumentException>(() =>
            TrainingSession.Start("Konu", new string('A', TrainingSession.DescriptionMaxLength + 1), ["forklift"], Now));
        Assert.Throws<ArgumentException>(() => TrainingSession.Start("Konu", null, [], Now));
        Assert.Throws<ArgumentException>(() => TrainingSession.Start("Konu", null, ["unknown"], Now));
        Assert.Throws<ArgumentException>(() => TrainingSession.Start("Konu", null, ["fire-extinguisher", "unknown"], Now));
        Assert.Throws<ArgumentException>(() =>
            TrainingSession.Start("Konu", null, ["fire-extinguisher", "fire-extinguisher"], Now));
    }

    [Fact]
    public void SessionAndParticipation_LifecycleAndDurationBounds()
    {
        var startedAt = Now;
        var session = TrainingSession.Start("Yüksekte çalışma", "Kısa bilgilendirme", ["working-at-height"], startedAt);

        // Oturum yalnız aktifken ve başlangıçtan sonraki bir anla bitirilebilir.
        Assert.Throws<ArgumentOutOfRangeException>(() => session.End(startedAt.AddTicks(-1)));
        Assert.True(session.IsActive);

        var endedAt = startedAt.AddSeconds(90);
        session.End(endedAt);
        Assert.False(session.IsActive);
        Assert.Equal(endedAt, session.EndedAtUtc);
        Assert.Throws<InvalidOperationException>(() => session.End(endedAt.AddSeconds(1)));
        Assert.Equal(endedAt, session.EndedAtUtc);

        // Katılım yaşam döngüsü ve süre aşağı yuvarlama.
        var userId = Guid.CreateVersion7();
        var participation = TrainingParticipation.Create(session.Id, userId, "Ayşe Yılmaz", startedAt);
        Assert.True(participation.IsOpen);
        Assert.NotEqual(Guid.Empty, participation.Id);
        Assert.Equal("Ayşe Yılmaz", participation.DisplayName);
        Assert.Equal(startedAt, participation.JoinedAtUtc);

        // Açık katılımda süre şu ana kadarki farkın tam saniye alt sınırıdır.
        Assert.Equal(0, participation.DurationSeconds(startedAt));
        Assert.Equal(0, participation.DurationSeconds(startedAt.AddMilliseconds(999)));
        Assert.Equal(1, participation.DurationSeconds(startedAt.AddSeconds(1).AddMilliseconds(999)));

        // Ayrılma UTC olarak kaydedilir; tam saniyeye aşağı yuvarlanır (4.9 sn -> 4).
        var leftAt = startedAt.AddSeconds(4).AddMilliseconds(900);
        participation.Leave(leftAt);
        Assert.False(participation.IsOpen);
        Assert.Equal(leftAt, participation.LeftAtUtc);

        // Kapanmış katılımın süresi ayrılma anından hesaplanır; Close dokunmaz.
        participation.Close(startedAt.AddSeconds(100));
        Assert.Equal(leftAt, participation.LeftAtUtc);
        Assert.Equal(4, participation.DurationSeconds(startedAt.AddSeconds(100)));

        // Çift ayrılma reddedilir.
        Assert.Throws<InvalidOperationException>(() => participation.Leave(leftAt.AddSeconds(1)));

        // Close açık katılımı bitiş anıyla kapatır.
        var open = TrainingParticipation.Create(session.Id, Guid.CreateVersion7(), "Mehmet Kaya", startedAt);
        open.Close(endedAt);
        Assert.False(open.IsOpen);
        Assert.Equal(endedAt, open.LeftAtUtc);
        Assert.Equal(90, open.DurationSeconds(endedAt.AddHours(1)));

        // Başlangıçtan önceki ayrılma ve sınır dışı ad alanları reddedilir.
        var another = TrainingParticipation.Create(session.Id, Guid.CreateVersion7(), "Zeynep Demir", startedAt);
        Assert.Throws<ArgumentOutOfRangeException>(() => another.Leave(startedAt.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => TrainingParticipation.Create(session.Id, userId, string.Empty, startedAt));
        Assert.Throws<ArgumentException>(() =>
            TrainingParticipation.Create(session.Id, userId, new string('A', TrainingParticipation.DisplayNameMaxLength + 1), startedAt));
        Assert.Throws<ArgumentException>(() => TrainingParticipation.Create(Guid.Empty, userId, "Ad", startedAt));
        Assert.Throws<ArgumentException>(() => TrainingParticipation.Create(session.Id, Guid.Empty, "Ad", startedAt));
    }

    private static TrainingPresentationSeed Seed(string title = "Sunum", SignageContentType type = SignageContentType.Text) =>
        new(Guid.CreateVersion7(), type, title, type == SignageContentType.Text ? "Gövde" : null, null);

    [Fact]
    public void Presentation_StartValidatesSnapshotListAndFirstItemStarts()
    {
        var seeds = new[]
        {
            Seed("Birinci"),
            Seed("İkinci", SignageContentType.Image),
            Seed("Üçüncü", SignageContentType.WebPage)
        };
        var session = TrainingSession.Start("Konu", null, ["forklift"], seeds, Now);

        Assert.Equal(3, session.PresentationItems.Count);
        Assert.Equal([1, 2, 3], session.PresentationItems.Select(item => item.Position).ToArray());
        Assert.Equal(["Birinci", "İkinci", "Üçüncü"], session.PresentationItems.Select(item => item.Title).ToArray());
        Assert.Equal(seeds.Select(seed => seed.SourceContentId), session.PresentationItems.Select(item => item.SourceContentId));
        Assert.Equal(1, session.CurrentPresentationPosition);
        Assert.Equal("Birinci", session.CurrentPresentationItem!.Title);
        Assert.All(session.PresentationItems, item => Assert.Equal(session.Id, item.SessionId));

        // Boş sunum: konum yok, görünüm bugünkü davranışla aynı kalır.
        var empty = TrainingSession.Start("Konu", null, ["forklift"], [], Now);
        Assert.Empty(empty.PresentationItems);
        Assert.Null(empty.CurrentPresentationPosition);
        Assert.Null(empty.CurrentPresentationItem);
        Assert.False(empty.MoveNext());
        Assert.False(empty.MovePrevious());
        Assert.Null(empty.CurrentPresentationPosition);
    }

    [Fact]
    public void Presentation_StartRejectsDuplicateInvalidAndTooManyItems()
    {
        Assert.Throws<ArgumentException>(() => TrainingSession.Start(
            "Konu", null, ["forklift"], Enumerable.Range(1, TrainingSession.MaxPresentationItems + 1)
                .Select(index => Seed($"İçerik {index}")).ToList(), Now));

        // Tam 50 geçerlidir.
        var max = TrainingSession.Start(
            "Konu", null, ["forklift"], Enumerable.Range(1, TrainingSession.MaxPresentationItems)
                .Select(index => Seed($"İçerik {index}")).ToList(), Now);
        Assert.Equal(TrainingSession.MaxPresentationItems, max.PresentationItems.Count);

        var duplicate = Guid.CreateVersion7();
        var sameId = new[]
        {
            new TrainingPresentationSeed(duplicate, SignageContentType.Text, "A", "Gövde", null),
            new TrainingPresentationSeed(duplicate, SignageContentType.Text, "B", "Gövde", null)
        };
        Assert.Throws<ArgumentException>(() => TrainingSession.Start("Konu", null, ["forklift"], sameId, Now));
        Assert.Throws<ArgumentException>(() => TrainingSession.Start(
            "Konu", null, ["forklift"],
            [new TrainingPresentationSeed(Guid.Empty, SignageContentType.Text, "A", "Gövde", null)], Now));
        Assert.Throws<ArgumentException>(() => TrainingSession.Start("Konu", null, ["forklift"], [Seed("  ")], Now));
    }

    [Fact]
    public void Presentation_MoveNextAndPrevious_AreBoundedAndNoOpAtEdges()
    {
        var session = TrainingSession.Start(
            "Konu", null, ["forklift"],
            [Seed("Birinci"), Seed("İkinci"), Seed("Üçüncü")], Now);

        // İlk içerikte Önceki etkisizdir.
        Assert.False(session.MovePrevious());
        Assert.Equal(1, session.CurrentPresentationPosition);

        Assert.True(session.MoveNext());
        Assert.Equal(2, session.CurrentPresentationPosition);
        Assert.Equal("İkinci", session.CurrentPresentationItem!.Title);

        Assert.True(session.MoveNext());
        Assert.Equal(3, session.CurrentPresentationPosition);

        // Son içerikte Sonraki etkisizdir.
        Assert.False(session.MoveNext());
        Assert.Equal(3, session.CurrentPresentationPosition);

        Assert.True(session.MovePrevious());
        Assert.Equal(2, session.CurrentPresentationPosition);

        // Bitmiş oturumda ilerletme reddedilir.
        session.End(Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => session.MoveNext());
        Assert.Throws<InvalidOperationException>(() => session.MovePrevious());
    }
}
