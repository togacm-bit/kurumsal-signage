namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// Konum değişiminde hava durumu önbelleğini temizleyip arka plan yenilemesini başlatan port
/// (spec 0034). Temizleme çağrısı yayın sırasından önce yapılmalıdır; yenileme zamanlayıcı
/// konumundan bağımsız olarak çalışır ve hata loglanır.
/// </summary>
public interface IWeatherRefreshTrigger
{
    void ClearCache();

    void StartLocationChangeRefresh();
}
