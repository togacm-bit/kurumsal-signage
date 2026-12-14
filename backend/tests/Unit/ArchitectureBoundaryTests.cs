using KurumsalSignage.Domain;

namespace KurumsalSignage.UnitTests;

public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void Domain_Should_Not_Reference_External_Frameworks()
    {
        var domainAssembly = typeof(AssemblyMarker).Assembly;
        var referencedAssemblies = domainAssembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.All(referencedAssemblies, name =>
        {
            Assert.DoesNotContain("EntityFramework", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Npgsql", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("AspNetCore", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("KurumsalSignage.Application", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("KurumsalSignage.Infrastructure", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("KurumsalSignage.Api", name, StringComparison.OrdinalIgnoreCase);
        });
    }
}
