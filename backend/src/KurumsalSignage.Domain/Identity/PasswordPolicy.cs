namespace KurumsalSignage.Domain.Identity;

public static class PasswordPolicy
{
    public const int MinimumLength = 8;

    public static bool IsValid(string? password) => password is { Length: >= MinimumLength };
}
