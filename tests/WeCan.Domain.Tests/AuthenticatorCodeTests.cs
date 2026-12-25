using System.Text;
using WeCan.Domain.Features.Staff;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class AuthenticatorCodeTests
{
    // The SHA-1 key of RFC 6238 appendix B.
    private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_111_111_111);

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1_111_111_109, "081804")]
    [InlineData(1_111_111_111, "050471")]
    [InlineData(1_234_567_890, "005924")]
    [InlineData(2_000_000_000, "279037")]
    [InlineData(20_000_000_000, "353130")]
    public void CodesMatchThePublishedVectors(long seconds, string code) =>
        Assert.Equal(code, AuthenticatorCode.At(Secret, DateTimeOffset.FromUnixTimeSeconds(seconds)));

    [Fact]
    public void OneStepOfDriftIsAccepted()
    {
        var step = Now.ToUnixTimeSeconds() / 30;
        foreach (var (steps, expected) in new[] { (-2, (long?)null), (-1, step - 1), (0, step), (1, step + 1), (2, null) })
        {
            var code = AuthenticatorCode.At(Secret, Now.AddSeconds(30 * steps));
            Assert.Equal(expected, AuthenticatorCode.Match(Secret, code, Now, lastStep: null));
        }
    }

    [Fact]
    public void ACodeWorksOnceAndOlderOnesNoLonger()
    {
        var used = AuthenticatorCode.Match(Secret, "050471", Now, lastStep: null);
        Assert.NotNull(used);
        Assert.Null(AuthenticatorCode.Match(Secret, "050471", Now, used));
        Assert.Null(AuthenticatorCode.Match(Secret, AuthenticatorCode.At(Secret, Now.AddSeconds(-30)), Now, used));
        Assert.NotNull(AuthenticatorCode.Match(Secret, AuthenticatorCode.At(Secret, Now.AddSeconds(30)), Now, used));
    }

    [Theory]
    [InlineData("050 471", true)]
    [InlineData(" 050471 ", true)]
    [InlineData("050472", false)]
    [InlineData("50471", false)]
    [InlineData("0050471", false)]
    [InlineData("05047a", false)]
    [InlineData("०५०४७१", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlySixDigitsAreCompared(string? typed, bool accepted) =>
        Assert.Equal(accepted, AuthenticatorCode.Match(Secret, typed, Now, lastStep: null) is not null);

    [Theory]
    [InlineData("", "")]
    [InlineData("f", "MY")]
    [InlineData("fo", "MZXQ")]
    [InlineData("foo", "MZXW6")]
    [InlineData("foob", "MZXW6YQ")]
    [InlineData("fooba", "MZXW6YTB")]
    [InlineData("foobar", "MZXW6YTBOI")]
    public void SecretsAreWrittenInBase32(string value, string expected) =>
        Assert.Equal(expected, AuthenticatorCode.ToText(Encoding.ASCII.GetBytes(value)));

    [Fact]
    public void TheSetupAddressNamesTheAppAndThePerson() =>
        Assert.Equal("otpauth://totp/WeCan%20Staff:a%2Bb%40example.com?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=WeCan%20Staff",
            AuthenticatorCode.SetupAddress(Secret, "a+b@example.com"));

    [Fact]
    public void SecretsAreRandomAndLongEnough()
    {
        var secret = AuthenticatorCode.GenerateSecret();
        Assert.Equal(20, secret.Length);
        Assert.NotEqual(secret, AuthenticatorCode.GenerateSecret());
    }
}
