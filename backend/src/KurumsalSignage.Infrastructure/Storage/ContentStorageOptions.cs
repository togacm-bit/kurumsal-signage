using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.Infrastructure.Storage;

/// <summary>
/// İçerik dosyalarının saklandığı dizin (spec 0006 R-9). <c>Signage:StoragePath</c>
/// boşsa kullanıcı veri dizini altında varsayılan klasör kullanılır; dizin web kökü dışındadır.
/// </summary>
public sealed record ContentStorageOptions(string StoragePath)
{
    public static ContentStorageOptions FromConfiguration(IConfiguration configuration)
    {
        var configured = configuration["Signage:StoragePath"];
        var path = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KurumsalSignage",
                "content")
            : configured.Trim();

        return new ContentStorageOptions(Path.GetFullPath(path));
    }
}
