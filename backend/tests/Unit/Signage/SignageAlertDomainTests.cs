using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class SignageAlertDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidatesBoundsAndDefaults()
    {
        Assert.Equal(120, SignageAlert.TitleMaxLength);
        Assert.Equal(500, SignageAlert.MessageMaxLength);
        Assert.Equal(10, SignageAlert.MinDurationSeconds);
        Assert.Equal(300, SignageAlert.MaxDurationSeconds);
        Assert.Equal(30, SignageAlert.DefaultDurationSeconds);

        // Tüm seviyeler ve sınır değerleri kabul edilir.
        foreach (var level in new[] { SignageAlertLevel.Info, SignageAlertLevel.Warning, SignageAlertLevel.Critical })
        {
            var alert = SignageAlert.SendNew(level, new string('B', 120), new string('M', 500), 300, Now);
            Assert.Equal(SignageAlert.SingletonId, alert.Id);
            Assert.Equal(level, alert.Level);
            Assert.Equal(Now, alert.SentAtUtc);
            Assert.Equal(Now.AddSeconds(300), alert.ExpiresAtUtc);
        }

        var min = SignageAlert.SendNew(SignageAlertLevel.Info, "B", "M", 10, Now);
        Assert.Equal(Now.AddSeconds(10), min.ExpiresAtUtc);
        Assert.Equal(10, min.RemainingSeconds(Now));

        // Aktiflik sınırı: süre dolduğu anda aktif değildir.
        Assert.True(min.IsActive(Now.AddSeconds(9)));
        Assert.False(min.IsActive(Now.AddSeconds(10)));
        Assert.Equal(0, min.RemainingSeconds(Now.AddSeconds(11)));
        Assert.Equal(1, min.RemainingSeconds(Now.AddSeconds(9).AddMilliseconds(200)));

        // Geçersiz alanlar reddedilir.
        Assert.Throws<ArgumentException>(() => SignageAlert.SendNew((SignageAlertLevel)99, "B", "M", 10, Now));
        Assert.Throws<ArgumentException>(() => SignageAlert.SendNew(SignageAlertLevel.Info, "", "M", 10, Now));
        Assert.Throws<ArgumentException>(() => SignageAlert.SendNew(SignageAlertLevel.Info, new string('B', 121), "M", 10, Now));
        Assert.Throws<ArgumentException>(() => SignageAlert.SendNew(SignageAlertLevel.Info, "B", "", 10, Now));
        Assert.Throws<ArgumentException>(() => SignageAlert.SendNew(SignageAlertLevel.Info, "B", new string('M', 501), 10, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SignageAlert.SendNew(SignageAlertLevel.Info, "B", "M", 9, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SignageAlert.SendNew(SignageAlertLevel.Info, "B", "M", 301, Now));

        // Yeni gönderim mevcut uyarıyı ezer ve kimliği/zaman damgasını günceller.
        var replacedAt = Now.AddSeconds(20);
        min.Send(SignageAlertLevel.Critical, "Yeni başlık", "Yeni mesaj", 15, replacedAt);
        Assert.Equal(SignageAlertLevel.Critical, min.Level);
        Assert.Equal("Yeni başlık", min.Title);
        Assert.Equal("Yeni mesaj", min.Message);
        Assert.Equal(replacedAt, min.SentAtUtc);
        Assert.Equal(replacedAt.AddSeconds(15), min.ExpiresAtUtc);
        Assert.True(min.IsActive(replacedAt));
    }
}
