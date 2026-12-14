using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageDbContextFactory : IDesignTimeDbContextFactory<SignageDbContext>
{
    public SignageDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings__Default ortam değişkeni gerekli: design-time veritabanı bağlantısı yapılandırılmamış (varsayılan kimlik bilgisi kullanılmaz).");
        }

        var options = new DbContextOptionsBuilder<SignageDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new SignageDbContext(options);
    }
}
