using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Api.Configuration;

public sealed record BootstrapAdminOptions(string Username, string DisplayName, string InitialPassword)
{
    public const string SectionName = "Identity:BootstrapAdmin";

    public static BootstrapAdminOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var username = section["Username"];
        var displayName = section["DisplayName"];
        var initialPassword = section["InitialPassword"];

        if (string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(displayName)
            || !PasswordPolicy.IsValid(initialPassword))
        {
            throw new InvalidOperationException(
                "Identity:BootstrapAdmin yapılandırması eksik veya geçersiz (kullanıcı adı, görünen ad ve en az 8 karakterlik ilk parola gerekli). Uygulama güvenli biçimde başlatılamıyor.");
        }

        return new BootstrapAdminOptions(username.Trim(), displayName.Trim(), initialPassword!);
    }
}
