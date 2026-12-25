using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PublicNamesTests
{
    [Theory]
    [InlineData("wecan_support_team")]
    [InlineData("WeCan")]
    [InlineData("We Can")]
    [InlineData("wecannepal")]
    [InlineData("the.real.wecan")]
    [InlineData("w3can")]
    [InlineData("w\u00E9can")]
    [InlineData("wecan2027")]
    [InlineData("admin_01")]
    [InlineData("4dmin")]
    [InlineData("adm1n")]
    [InlineData("Ram Official")]
    [InlineData("supportteam")]
    [InlineData("moderator.ktm")]
    [InlineData("ＡＤＭＩＮ")]
    [InlineData("\u0430dmin")]
    [InlineData("wec\u0430n")]
    [InlineData("वीक्यान")]
    [InlineData("विक्यान टोली")]
    [InlineData("एडमिन")]
    public void ANameOfTheTeamIsProtected(string name) => Assert.True(PublicNames.IsProtected(name));

    [Theory]
    [InlineData("asha_rai")]
    [InlineData("Prabin Dikshit")]
    [InlineData("Swe Cantor")]
    [InlineData("Adminul Haque")]
    [InlineData("Kedar Helper")]
    [InlineData("team.sagarmatha")]
    [InlineData("Officer Thapa")]
    [InlineData("Modesh")]
    [InlineData("सरिता वाग्ले")]
    [InlineData("क्यान बहादुर")]
    [InlineData("Weekend Hiker 24")]
    [InlineData("user_81723")]
    [InlineData("Ren\u00E9e Gurung")]
    public void AnOrdinaryNameIsNot(string name) => Assert.False(PublicNames.IsProtected(name));

    [Theory]
    [InlineData("turnip99")]
    [InlineData("99_turnip")]
    [InlineData("turn1p")]
    [InlineData("Mr Turn!p")]
    [InlineData("turnip")]
    public void ABannedWordIsReadBehindDigitsAndSigns(string name) =>
        Assert.Contains(PublicNames.Readings(name), reading => !new BannedWordList(["turnip"]).Allows(reading));

    [Theory]
    [InlineData("turnipson")]
    [InlineData("saturn1pm")]
    [InlineData("ram4sita")]
    public void APartOfAWordIsNot(string name) =>
        Assert.All(PublicNames.Readings(name), reading => Assert.True(new BannedWordList(["turnip"]).Allows(reading)));
}
