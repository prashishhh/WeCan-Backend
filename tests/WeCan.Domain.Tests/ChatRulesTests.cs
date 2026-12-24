using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class ChatRulesTests
{
    [Theory]
    [InlineData("  Namaste!\r\nFree on Saturday?  ", "Namaste!\nFree on Saturday?")]
    [InlineData("नमस्ते 👨‍👩‍👧", "नमस्ते 👨‍👩‍👧")]
    public void AMessageIsCleaned(string input, string expected) =>
        Assert.Equal(expected, MessageText.TryCreate(input)?.Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n ")]
    [InlineData("a\0b")]
    [InlineData("a\u202Eb")]
    public void AWrongMessageIsRefused(string? input) => Assert.Null(MessageText.TryCreate(input));

    [Fact]
    public void AMessageHasAtMostTwoThousandCharacters()
    {
        Assert.NotNull(MessageText.TryCreate(new string('a', 2000)));
        Assert.Null(MessageText.TryCreate(new string('a', 2001)));
    }

    [Fact]
    public void EveryLinkKindHasItsOwnCode()
    {
        var kinds = Enum.GetValues<ChatLinkKind>();
        Assert.Equal(kinds.Length, kinds.Select(ChatRules.Code).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => ChatRules.Code(0));
    }

    [Fact]
    public void AMessageCanBeReportedForEverythingButWrongPlaceData()
    {
        Assert.Equal(ReportTarget.Message, ReportCodes.ParseTarget("message"));
        Assert.All(Enum.GetValues<ReportReason>(), reason => Assert.Equal(
            reason is not ReportReason.IncorrectPlaceData, ReportRules.Fits(ReportTarget.Message, reason)));
    }
}
