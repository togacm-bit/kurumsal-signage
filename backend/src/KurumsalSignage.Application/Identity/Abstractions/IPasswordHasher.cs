namespace KurumsalSignage.Application.Identity.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string hash);

    /// <summary>
    /// Runs a verification with the same cost as <see cref="Verify(string, string)"/> against a
    /// fixed dummy hash, so unknown, inactive or locked accounts do not leak their existence
    /// through response timing.
    /// </summary>
    bool VerifyDummy(string password);
}
