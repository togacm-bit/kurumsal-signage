namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// İçerik dosyalarının web kökü dışındaki depolama soyutlaması (spec 0006 R-9). Saklama yolu
/// istemciye hiçbir zaman dönmez; dosya adı sunucu tarafından rastgele üretilir.
/// </summary>
public interface IContentFileStorage
{
    /// <summary>Akışı <paramref name="extension"/> uzantılı rastgele bir ada kaydeder ve üretilen adı döner.</summary>
    Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken);

    /// <summary>Depodaki dosyayı okuma akışı olarak açar; dosya yoksa null.</summary>
    Stream? OpenRead(string fileName);

    void Delete(string fileName);
}
