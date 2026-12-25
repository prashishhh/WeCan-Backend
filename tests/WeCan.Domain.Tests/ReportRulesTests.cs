using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class ReportRulesTests
{
    [Fact]
    public void EveryReasonHasOneCode()
    {
        var codes = new[]
        {
            "harassment", "impersonation", "scam", "unsafe_activity", "objectionable_content", "incorrect_place_data",
            "under_age", "self_harm", "child_abuse", "threat"
        };

        Assert.Equal(Enum.GetValues<ReportReason>(), codes.Select(code => ReportCodes.ParseReason(code)!.Value));
        Assert.Null(ReportCodes.ParseReason("Harassment"));
        Assert.Null(ReportCodes.ParseReason(null));
        Assert.Equal(ReportTarget.Profile, ReportCodes.ParseTarget("profile"));
        Assert.Null(ReportCodes.ParseTarget("unknown"));
    }

    [Fact]
    public void AProfileIsNeverReportedForWrongPlaceData()
    {
        Assert.True(ReportRules.Fits(ReportTarget.Profile, ReportReason.Harassment));
        Assert.False(ReportRules.Fits(ReportTarget.Profile, ReportReason.IncorrectPlaceData));
    }

    [Theory]
    [InlineData(ReportReason.IncorrectPlaceData, true)]
    [InlineData(ReportReason.Scam, true)]
    [InlineData(ReportReason.UnsafeActivity, true)]
    [InlineData(ReportReason.ObjectionableContent, true)]
    [InlineData(ReportReason.Harassment, false)]
    [InlineData(ReportReason.Impersonation, false)]
    [InlineData(ReportReason.UnderAge, false)]
    [InlineData(ReportReason.SelfHarm, false)]
    [InlineData(ReportReason.ChildAbuse, false)]
    [InlineData(ReportReason.Threat, false)]
    public void APlaceIsNoPerson(ReportReason reason, bool fits) =>
        Assert.Equal(fits, ReportRules.Fits(ReportTarget.Place, reason));

    [Theory]
    [InlineData(ReportReason.Impersonation, false, false)]
    [InlineData(ReportReason.Scam, false, false)]
    [InlineData(ReportReason.ObjectionableContent, false, false)]
    [InlineData(ReportReason.IncorrectPlaceData, false, false)]
    [InlineData(ReportReason.Harassment, true, false)]
    [InlineData(ReportReason.UnsafeActivity, true, false)]
    [InlineData(ReportReason.UnderAge, true, false)]
    [InlineData(ReportReason.SelfHarm, true, true)]
    [InlineData(ReportReason.ChildAbuse, true, true)]
    [InlineData(ReportReason.Threat, true, true)]
    public void EveryReasonSaysHowSoonSomebodyLooks(ReportReason reason, bool urgent, bool critical) =>
        Assert.Equal((urgent, critical), (ReportRules.IsUrgent(reason), ReportRules.IsCritical(reason)));

    [Fact]
    public void ANoteIsTrimmedAndKeepsItsLines() =>
        Assert.Equal("He asked for money.\nTwice.", ReportNote.TryCreate(" He asked for money.\r\nTwice. ")!.Value);

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("hidden \u202E text")]
    [InlineData("nul \0 text")]
    [InlineData("broken \uD800 text")]
    public void EmptyAndBrokenNotesAreRefused(string? text) => Assert.Null(ReportNote.TryCreate(text));

    [Fact]
    public void ANoteHasALimit()
    {
        Assert.NotNull(ReportNote.TryCreate(new string('a', ReportNote.MaxLength)));
        Assert.Null(ReportNote.TryCreate(new string('a', ReportNote.MaxLength + 1)));
    }
}
