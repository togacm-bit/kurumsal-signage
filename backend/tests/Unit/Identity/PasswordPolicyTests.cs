using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.UnitTests.Identity;

public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData("uzun-bir-parola", true)]
    public void PasswordShorterThan8_IsRejected(string? password, bool expected)
    {
        Assert.Equal(expected, PasswordPolicy.IsValid(password));
    }
}
