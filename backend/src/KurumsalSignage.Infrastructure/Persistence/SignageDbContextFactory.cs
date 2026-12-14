using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageDbContextFactory : IDesignTimeDbContextFactory<SignageDbContext>
{
    public SignageDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=kurumsal_signage;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<SignageDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new SignageDbContext(options);
    }
}
