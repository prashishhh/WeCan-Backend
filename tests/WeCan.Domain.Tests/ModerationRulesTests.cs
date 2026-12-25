using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

/// <summary>Rules, codes and inputs of the work of staff.</summary>
public sealed class ModerationRulesTests
{
    [Fact]
    public void ARuleIsAnyReportReasonThatAPersonCanBreak()
    {
        foreach (var reason in Enum.GetValues<ReportReason>())
        {
            Assert.Equal(reason, ReportCodes.ParseReason(ReportCodes.Code(reason)));
            Assert.Equal(reason is ReportReason.IncorrectPlaceData or ReportReason.SelfHarm ? null : reason,
                ModerationRules.Rule(ReportCodes.Code(reason)));
        }

        Assert.Null(ModerationRules.Rule(null));
        Assert.Null(ModerationRules.Rule("SCAM"));
    }

    [Fact]
    public void AnUrgentCaseIsDueWithinAnHourAfterItBecameUrgent()
    {
        var since = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

        Assert.Equal(since.AddHours(24), ModerationRules.DueAt(since, urgentSince: null));
        Assert.Equal(since.AddHours(6), ModerationRules.DueAt(since, since.AddHours(5)));
    }

    [Fact]
    public void EveryStoredNumberHasItsOwnCode()
    {
        AssertCodes(Enum.GetValues<StaffActionKind>(), StaffRules.Code);
        AssertCodes(Enum.GetValues<ReportTarget>(), ReportCodes.Code);
        AssertCodes(Enum.GetValues<ReportCaseOutcome>(), ModerationRules.Code);
        AssertCodes(Enum.GetValues<RestrictionKind>(), ModerationRules.Code);
        AssertCodes(Enum.GetValues<AccountNoticeKind>(), ModerationRules.Code);
        AssertCodes(Enum.GetValues<QueueItemKind>(), ModerationRules.Code);
        AssertCodes(Enum.GetValues<AccountStatus>(), ModerationRules.Code);
        AssertCodes(Enum.GetValues<NotificationKind>(), NotificationRules.Code);
        AssertCodes(Enum.GetValues<PhotoState>(), PhotoRules.Code);
        AssertCodes(Enum.GetValues<PhotoRefusal>(), PhotoRules.Code);
        AssertCodes(Enum.GetValues<PhotoSize>(), PhotoRules.Code);
        AssertCodes(Enum.GetValues<PhotoPurpose>(), PhotoRules.Code);
        AssertCodes(Enum.GetValues<BanIdentifierKind>(), BanRecordRules.Code);
        AssertCodes(Enum.GetValues<SignUpReviewState>(), BanRecordRules.Code);
        Assert.Throws<ArgumentOutOfRangeException>(() => ModerationRules.Code((RestrictionKind)9));
    }

    [Fact]
    public void APhoneNumberAloneNeverStopsASignUp()
    {
        Assert.False(BanRecordRules.StopsSignUp([]));
        Assert.False(BanRecordRules.StopsSignUp([BanIdentifierKind.Phone]));
        Assert.True(BanRecordRules.StopsSignUp([BanIdentifierKind.Phone, BanIdentifierKind.Email]));
        Assert.True(BanRecordRules.StopsSignUp([BanIdentifierKind.Google]));
        Assert.Null(BanRecordRules.Answer("banned"));
        Assert.Equal(SignUpReviewAnswer.DifferentPerson, BanRecordRules.Answer("different_person"));
    }

    [Fact]
    public void ARefusalAndASizeAreReadByTheirExactCode()
    {
        Assert.All(Enum.GetValues<PhotoRefusal>(), refusal =>
            Assert.Equal(refusal, PhotoRules.Refusal(PhotoRules.Code(refusal))));
        Assert.All(Enum.GetValues<PhotoSize>(), size => Assert.Equal(size, PhotoRules.Size(PhotoRules.Code(size))));
        Assert.Null(PhotoRules.Refusal("Unclear"));
        Assert.Null(PhotoRules.Refusal(null));
        Assert.Null(PhotoRules.Size("../large"));
    }

    [Fact]
    public void ACoverDoesNotHaveToShowAPerson()
    {
        Assert.All(Enum.GetValues<PhotoRefusal>(), refusal => Assert.True(PhotoRules.Fits(refusal, PhotoPurpose.Profile)));
        Assert.False(PhotoRules.Fits(PhotoRefusal.NotYourself, PhotoPurpose.EventCover));
        Assert.False(PhotoRules.Fits(PhotoRefusal.NotYourself, PhotoPurpose.CommunityCover));
        Assert.True(PhotoRules.Fits(PhotoRefusal.Unclear, PhotoPurpose.EventCover));
    }

    [Theory]
    [InlineData("  Call   Girl ", "en", "call girl")]
    [InlineData("मुजी", "ne", "मुजी")]
    [InlineData("4x", "en", "4x")]
    public void ABannedWordIsKeptInOneForm(string text, string language, string kept)
    {
        var word = BannedWord.TryCreate(text, language)!;
        Assert.Equal((kept, language), (word.Text, word.Language));
        Assert.False(new BannedWordList([word.Text]).Allows($"So: {text.ToUpperInvariant()}!"));
    }

    [Theory]
    [InlineData(null, "en")]
    [InlineData(" ", "en")]
    [InlineData("a", "en")]
    [InlineData("a!", "en")]
    [InlineData("!!", "en")]
    [InlineData("word", "fr")]
    [InlineData("word", null)]
    [InlineData("wo\u202Erd", "en")]
    public void ABannedWordNeedsTwoLettersAndAKnownLanguage(string? text, string? language) =>
        Assert.Null(BannedWord.TryCreate(text, language));

    [Theory]
    [InlineData("sita.rai", AccountSearchKind.Username, "SITA.RAI")]
    [InlineData(" @Sita ", AccountSearchKind.Username, "SITA")]
    [InlineData("sita@example.com", AccountSearchKind.Email, "SITA@EXAMPLE.COM")]
    [InlineData("+977 98-4123 4567", AccountSearchKind.Phone, "+9779841234567")]
    public void ASearchTellsTheThreeWaysApart(string text, AccountSearchKind kind, string value) =>
        Assert.Equal(new AccountSearch(kind, value), AccountSearch.TryCreate(text));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("@")]
    [InlineData("two words")]
    [InlineData("+123")]
    [InlineData("+12345678x")]
    [InlineData("line\nbreak")]
    public void ASearchRefusesEverythingElse(string? text) => Assert.Null(AccountSearch.TryCreate(text));

    private static void AssertCodes<T>(T[] values, Func<T, string> code) =>
        Assert.Equal(values.Length, values.Select(code).Distinct(StringComparer.Ordinal).Count());
}
