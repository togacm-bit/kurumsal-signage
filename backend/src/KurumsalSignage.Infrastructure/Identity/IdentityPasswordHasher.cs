using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace KurumsalSignage.Infrastructure.Identity;

public sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(user: null!, password);

    public bool Verify(string password, string hash) =>
        _hasher.VerifyHashedPassword(user: null!, hash, password) != PasswordVerificationResult.Failed;
}
