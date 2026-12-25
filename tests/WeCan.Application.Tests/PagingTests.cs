using WeCan.Application.Paging;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class PagingTests
{
    private static readonly PageCursor Cursor =
        new(new DateTimeOffset(2026, 12, 24, 13, 30, 5, 123, 456, TimeSpan.Zero), Guid.CreateVersion7());

    [Fact]
    public void ACursorSurvivesTheRoundTrip()
    {
        var text = Cursor.Encode();
        Assert.Equal(Cursor, PageCursor.TryParse(text));
        Assert.Matches("^[A-Za-z0-9_-]{32}$", text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!")]
    [InlineData("________________________________")]
    [InlineData("  AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void OtherTextIsNotACursor(string? text) => Assert.Null(PageCursor.TryParse(text));

    [Fact]
    public void APageRequestIsChecked()
    {
        Assert.Equal(new PageRequest(null, PageRequest.DefaultLimit), PageRequest.TryCreate(null, null));
        Assert.Equal(new PageRequest(Cursor, 50), PageRequest.TryCreate(Cursor.Encode(), 50));
        Assert.Null(PageRequest.TryCreate("abc", null));
        Assert.Null(PageRequest.TryCreate(null, 0));
        Assert.Null(PageRequest.TryCreate(null, 51));
    }

    [Fact]
    public void AnotherPageFollowsOnlyWhenMoreWasFound()
    {
        var request = new PageRequest(null, 2);
        var at = (int item) => new PageCursor(Cursor.At.AddSeconds(item), Cursor.Id);

        Assert.Equal(3, request.Fetch);
        Assert.Null(request.ToPage([1, 2], at).Next);
        var page = request.ToPage([1, 2, 3], at);
        Assert.Equal([1, 2], page.Items);
        Assert.Equal(at(2), page.Next);
    }
}
