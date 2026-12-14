using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace KurumsalSignage.Infrastructure.Identity;

public sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();
    private readonly string _dummyHash =
        new PasswordHasher<User>().HashPassword(user: null!, Guid.NewGuid().ToString("N"));

    public string Hash(string password) => _hasher.HashPassword(user: null!, password);

    public bool Verify(string password, string hash) =>
        _hasher.VerifyHashedPassword(user: null!, hash, password) != PasswordVerificationResult.Failed;

    public bool VerifyDummy(string password) =>
        _hasher.VerifyHashedPassword(user: null!, _dummyHash, password) != PasswordVerificationResult.Failed;
}
