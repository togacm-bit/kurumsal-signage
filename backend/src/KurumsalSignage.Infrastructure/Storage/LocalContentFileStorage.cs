using KurumsalSignage.Application.Signage.Abstractions;

namespace KurumsalSignage.Infrastructure.Storage;

/// <summary>
/// İçerik dosyalarını yerel diske, web kökü dışında rastgele <see cref="Guid"/> adıyla kaydeder
/// (spec 0006 R-9). Orijinal dosya adı hiçbir zaman yol olarak kullanılmaz.
/// </summary>
public sealed class LocalContentFileStorage : IContentFileStorage
{
    private readonly string _rootPath;

    public LocalContentFileStorage(ContentStorageOptions options)
    {
        _rootPath = options.StoragePath;
    }

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_rootPath);
        var fileName = Guid.NewGuid().ToString("N") + extension;
        var path = Path.Combine(_rootPath, fileName);

        try
        {
            await using var target = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);
            await content.CopyToAsync(target, cancellationToken);
            await target.FlushAsync(cancellationToken);
        }
        catch
        {
            // Yarım yazılmış dosyayı bırakma (B-29); temizlik hatası asıl istisnayı gölgelemez.
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            throw;
        }

        return fileName;
    }

    public Stream? OpenRead(string fileName)
    {
        var path = Resolve(fileName);
        return File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
            : null;
    }

    public void Delete(string fileName)
    {
        var path = Resolve(fileName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string Resolve(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName))
        {
            throw new ArgumentException("Geçersiz depolama dosya adı.", nameof(fileName));
        }

        return Path.Combine(_rootPath, fileName);
    }
}
