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
    public async Task ViewerParticipantInstructor_AreDeniedEveryAdminMutation()
    {
        var admin = await CreateAdminClientAsync();
        using var adminMe = await admin.GetAsync("/api/auth/me");
        using var adminJson = await ReadJsonAsync(adminMe);
        var adminId = adminJson.RootElement.GetProperty("id").GetGuid();

        foreach (var role in new[] { UserRole.SafetySpecialist, UserRole.Viewer, UserRole.Participant })
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"matrix-{role}", role);

            using var list = await client.GetAsync("/api/users");
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);

            using var create = await CreateUserAsync(client, $"matrix-target-{role}", UserRole.Viewer);
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);

            using var changeRole = await PatchAsync(
                client,
                $"/api/users/{adminId}/role",
                new { role = "Viewer" });
            Assert.Equal(HttpStatusCode.Forbidden, changeRole.StatusCode);

            using var reset = await PostAsync(
                client,
                $"/api/users/{adminId}/reset-password",
                new { temporaryPassword = "temporary-pass-123" });
            Assert.Equal(HttpStatusCode.Forbidden, reset.StatusCode);

            using var deactivate = await PostWithoutBodyAsync(
                client,
                $"/api/users/{adminId}/deactivate");
            Assert.Equal(HttpStatusCode.Forbidden, deactivate.StatusCode);

            using var revoke = await PostWithoutBodyAsync(
                client,
                $"/api/users/{adminId}/sessions/{Guid.NewGuid()}/revoke");
            Assert.Equal(HttpStatusCode.Forbidden, revoke.StatusCode);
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
    public async Task PresentationMutations_AllowOnlyManagers_AndRequireAuthentication()
    {
        var admin = await CreateAdminClientAsync();
        foreach (var url in new[]
                 {
                     "/api/training/sessions/active/presentation/next",
                     "/api/training/sessions/active/presentation/previous"
                 })
        {
            foreach (var role in new[] { UserRole.Viewer, UserRole.Participant })
            {
                var (client, _) = await CreateActiveUserAsync(admin, $"matrix-pres-{role}-{url.GetHashCode():X}", role);
                using var denied = await PostWithoutBodyAsync(client, url);
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            }

            var anonymous = await CreateClientAndWaitAsync();
            using var unauthorized = await anonymous.PostAsync(url, content: null);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

            // Yönetici ve İSG Sorumlusu yetkilidir; aktif sunum olmadığı için Türkçe 409 döner.
            var (specialist, _) = await CreateActiveUserAsync(
                admin, $"matrix-pres-specialist-{url.GetHashCode():X}", UserRole.SafetySpecialist);
            using var forbidden = await PostWithoutBodyAsync(specialist, url);
            Assert.Equal(HttpStatusCode.Conflict, forbidden.StatusCode);
            Assert.Contains("sunum içeriği yok", await ReadTitleAsync(forbidden));
        }

        // Medya ucu anonimde 401, yetkisiz rol için Türkçe hata; yanıt içerik/stack sızdırmaz.
        var anonymousMedia = await CreateClientAndWaitAsync();
        using var media = await anonymousMedia.GetAsync(
            $"/api/training/presentation/{Guid.NewGuid()}/items/1/file");
        Assert.Equal(HttpStatusCode.Unauthorized, media.StatusCode);
    }

    private static async Task<string> ReadTitleAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("title").GetString() ?? string.Empty;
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
