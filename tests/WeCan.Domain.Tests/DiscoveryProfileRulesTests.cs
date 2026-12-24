using WeCan.Domain.Features.Profiles;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class DiscoveryProfileRulesTests
{
    [Fact]
    public void EveryIntentHasOneCodeAndDatingHasNone()
    {
        var codes = Enum.GetValues<Intent>().Select(IntentCodes.Code).ToArray();

        Assert.Equal(["friendship", "socializing", "activities", "study", "fitness", "exploration",
            "professional_networking"], codes);
        Assert.All(Enum.GetValues<Intent>(), intent => Assert.Equal(intent, IntentCodes.Parse(IntentCodes.Code(intent))));
        foreach (var other in new[] { "dating", "Friendship", "1", "", null })
        {
            Assert.Null(IntentCodes.Parse(other));
        }
    }

    [Theory]
    [InlineData("coffee-and-tea", true)]
    [InlineData("np-kaski-pokhara", true)]
    [InlineData("a", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("a--b", false)]
    [InlineData("Coffee", false)]
    [InlineData("a b", false)]
    [InlineData("a\0", false)]
    [InlineData("काठमाडौँ", false)]
    public void ChoiceCodesHaveOneForm(string? code, bool valid) =>
        Assert.Equal(valid, DiscoveryProfileRules.IsChoiceCode(code));

    [Fact]
    public void AnOverlongChoiceCodeIsRefused()
    {
        Assert.True(DiscoveryProfileRules.IsChoiceCode(new string('a', DiscoveryProfileRules.ChoiceCodeMaxLength)));
        Assert.False(DiscoveryProfileRules.IsChoiceCode(new string('a', DiscoveryProfileRules.ChoiceCodeMaxLength + 1)));
    }

    [Fact]
    public void MissingFieldsAreNamedInOrder()
    {
        Assert.Equal([ProfileField.Intents, ProfileField.Interests, ProfileField.Area, ProfileField.Bio,
            ProfileField.Photo], DiscoveryProfileRules.Missing(false, false, false, false, false));
        Assert.Equal([ProfileField.Area, ProfileField.Photo],
            DiscoveryProfileRules.Missing(true, true, false, true, false));
        Assert.Empty(DiscoveryProfileRules.Missing(true, true, true, true, true));
    }

    [Theory]
    [InlineData("po", true)]
    [InlineData("  Pokhara ", true)]
    [InlineData("का", true)]
    [InlineData("p", false)]
    [InlineData("p1", false)]
    [InlineData("--", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    [InlineData("po\0", false)]
    [InlineData("po\uD800", false)]
    public void AnAreaSearchNeedsTwoLetters(string? text, bool valid) =>
        Assert.Equal(valid, AreaQuery.TryCreate(text) is not null);

    [Fact]
    public void AnAreaSearchIsBounded()
    {
        Assert.NotNull(AreaQuery.TryCreate(new string('a', AreaQuery.MaxLength)));
        Assert.Null(AreaQuery.TryCreate(new string('a', AreaQuery.MaxLength + 1)));
    }
}
