using System.Net;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AccessMatrixTests : IdentityTestBase
{
    public AccessMatrixTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task ViewerParticipantInstructor_AreDeniedAdminEndpoints()
    {
        var admin = await CreateAdminClientAsync();

        foreach (var role in new[] { UserRole.SafetySpecialist, UserRole.Viewer, UserRole.Participant })
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"matrix-{role}", role);

            using var list = await client.GetAsync("/api/users");
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);

            using var create = await CreateUserAsync(admin, $"matrix-target-{role}", UserRole.Viewer);
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        }
    }

    [Fact]
    public async Task DeniedTargetResponse_DoesNotRevealExistence()
    {
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "matrix-viewer", UserRole.Viewer);

        using var adminMe = await admin.GetAsync("/api/auth/me");
        using var adminJson = await ReadJsonAsync(adminMe);
        var existingId = adminJson.RootElement.GetProperty("id").GetGuid();

        using var existing = await viewer.GetAsync($"/api/users/{existingId}/sessions");
        using var missing = await viewer.GetAsync($"/api/users/{Guid.NewGuid()}/sessions");

        Assert.Equal(HttpStatusCode.Forbidden, existing.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);

        var existingBody = await existing.Content.ReadAsStringAsync();
        var missingBody = await missing.Content.ReadAsStringAsync();
        Assert.Equal(existingBody, missingBody);
        Assert.DoesNotContain("bulunamadı", existingBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bulunamadı", missingBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnauthenticatedRequest_Returns401WithoutDetails()
    {
        var client = await CreateClientAndWaitAsync();

        using var response = await client.GetAsync("/api/users");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Npgsql", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stack", body, StringComparison.OrdinalIgnoreCase);
    }
}
