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
            "harassment", "impersonation", "scam", "unsafe_activity", "objectionable_content", "incorrect_place_data"
        };

        Assert.Equal(Enum.GetValues<ReportReason>(), codes.Select(code => ReportCodes.ParseReason(code)!.Value));
        Assert.Null(ReportCodes.ParseReason("Harassment"));
        Assert.Null(ReportCodes.ParseReason(null));
        Assert.Equal(ReportTarget.Profile, ReportCodes.ParseTarget("profile"));
        Assert.Null(ReportCodes.ParseTarget("message"));
    }

    [Fact]
    public void AProfileIsNeverReportedForWrongPlaceData()
    {
        Assert.True(ReportRules.Fits(ReportTarget.Profile, ReportReason.Harassment));
        Assert.False(ReportRules.Fits(ReportTarget.Profile, ReportReason.IncorrectPlaceData));
    }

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
