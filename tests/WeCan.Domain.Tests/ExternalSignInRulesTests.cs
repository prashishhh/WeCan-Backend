using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class ExternalSignInRulesTests
{
    // A PKCE S256 pair from RFC 7636 appendix B.
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    [Fact]
    public void TheVerifierMatchesOnlyItsOwnChallenge()
    {
        Assert.True(ExternalSignInRules.VerifierMatches(Verifier, Challenge));
        Assert.False(ExternalSignInRules.VerifierMatches("x" + Verifier[1..], Challenge));
        Assert.False(ExternalSignInRules.VerifierMatches(Challenge, Challenge));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjX!")]
    public void AMalformedVerifierNeverMatches(string? verifier) =>
        Assert.False(ExternalSignInRules.VerifierMatches(verifier, Challenge));

    [Fact]
    public void SecretsAreRandomAndWellFormed()
    {
        var first = ExternalSignInRules.GenerateSecret();
        Assert.True(ExternalSignInRules.IsWellFormedSecret(first));
        Assert.NotEqual(first, ExternalSignInRules.GenerateSecret());
        Assert.False(ExternalSignInRules.IsWellFormedSecret(first[..42]));
        Assert.False(ExternalSignInRules.IsWellFormedSecret(first[..42] + "="));
        Assert.False(ExternalSignInRules.IsWellFormedSecret(null));
    }

    [Theory]
    [InlineData("1234567890", true)]
    [InlineData("google-subject_01", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("with space", false)]
    [InlineData("tab\there", false)]
    [InlineData("é", false)]
    public void SubjectsArePrintableAscii(string? subject, bool valid) =>
        Assert.Equal(valid, ExternalSignInRules.IsValidSubject(subject));

    [Fact]
    public void SubjectsHaveAnUpperLength()
    {
        Assert.True(ExternalSignInRules.IsValidSubject(new string('a', ExternalSignInRules.MaxSubjectLength)));
        Assert.False(ExternalSignInRules.IsValidSubject(new string('a', ExternalSignInRules.MaxSubjectLength + 1)));
    }

    [Fact]
    public void ProvidersHaveTheirStoredNames()
    {
        Assert.Equal("Google", ExternalSignInRules.StoredName(ExternalProvider.Google));
        Assert.Equal("Apple", ExternalSignInRules.StoredName(ExternalProvider.Apple));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExternalSignInRules.StoredName((ExternalProvider)9));
    }

    [Fact]
    public void LifetimesMatchTheDatabaseLimits()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), ExternalSignInRules.TicketLifetime);
        Assert.Equal(TimeSpan.FromMinutes(2), ExternalSignInRules.HandoffLifetime);
    }
}
