using WeCan.Domain.Features.Bands;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class BandReadingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 7, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Slot = new(2026, 12, 28, 11, 45, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("2026-12-28T06:15:00+05:45", "2026-12-28T00:30:00Z")]
    [InlineData("2026-12-28T06:15:00Z", "2026-12-28T06:15:00Z")]
    [InlineData("2026-12-28T06:15:00", null)]
    [InlineData("2026-12-28", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ATimeNeedsAnOffset(string? text, string? utc)
    {
        var time = BandReadings.ParseTime(text);
        Assert.Equal(utc is null ? null : DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture),
            time);
        Assert.Equal(TimeSpan.Zero, time?.Offset ?? TimeSpan.Zero);
    }

    [Theory]
    [InlineData(1, null, null, true)]
    [InlineData(5_000, 15_000, 1_000, true)]
    [InlineData(0, null, null, false)]
    [InlineData(5_001, null, null, false)]
    [InlineData(10, -1, null, false)]
    [InlineData(10, 15_001, null, false)]
    [InlineData(10, null, 1_001, false)]
    public void StepsMustBePossible(int steps, int? meters, int? calories, bool kept) => Assert.Equal(kept ? 1 : 0,
        BandReadings.Kept([new StepSlot(Slot, steps, meters, calories)], Now.AddDays(-9), Now).Count);

    [Theory]
    [InlineData(24, false)]
    [InlineData(25, true)]
    [InlineData(250, true)]
    [InlineData(251, false)]
    public void AHeartRateMustBePossible(int beats, bool kept) => Assert.Equal(kept ? 1 : 0,
        BandReadings.Kept([new HeartRate(Slot, beats)], Now.AddDays(-9), Now).Count);

    [Fact]
    public void ReadingsBelongToTheTimeOfTheConnection()
    {
        // The band was connected within the slot, so the slot counts and an earlier heart rate does not.
        var connectedAt = Slot.AddMinutes(5);
        Assert.Single(BandReadings.Kept([new StepSlot(Slot, 10, null, null),
            new StepSlot(Slot.AddMinutes(-15), 10, null, null)], connectedAt, Now));
        Assert.Single(BandReadings.Kept([new HeartRate(Slot, 70), new HeartRate(connectedAt, 70)], connectedAt, Now));
        Assert.Empty(BandReadings.Kept([new HeartRate(Now.AddDays(-32), 70), new HeartRate(Now.AddMinutes(11), 70)],
            Now.AddDays(-60), Now));
    }

    [Fact]
    public void ADayFollowsTheClockOfThePlace()
    {
        var nepal = BandDay.Of(new DateOnly(2026, 12, 28), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu"));
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 18, 15, 0, TimeSpan.Zero), nepal.From);
        Assert.Equal(TimeSpan.FromHours(24), nepal.Until - nepal.From);

        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        Assert.Equal(TimeSpan.FromHours(23), Length(new DateOnly(2026, 3, 29)));
        Assert.Equal(TimeSpan.FromHours(25), Length(new DateOnly(2026, 10, 25)));

        TimeSpan Length(DateOnly date)
        {
            var day = BandDay.Of(date, berlin);
            return day.Until - day.From;
        }
    }

    [Fact]
    public void DaysFollowEachOtherWhereMidnightIsMissingOrComesTwice()
    {
        // In Cuba the clock jumps over midnight in spring, and midnight comes twice in autumn.
        var havana = TimeZoneInfo.FindSystemTimeZoneById("America/Havana");
        for (var date = new DateOnly(2026, 1, 1); date.Year == 2026; date = date.AddDays(1))
        {
            var day = BandDay.Of(date, havana);
            Assert.Equal(day.Until, BandDay.Of(date.AddDays(1), havana).From);
            Assert.InRange(day.Until - day.From, TimeSpan.FromHours(23), TimeSpan.FromHours(25));
        }
    }
}
