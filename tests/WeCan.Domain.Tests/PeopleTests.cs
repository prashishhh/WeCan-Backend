using WeCan.Domain.Features.People;
using WeCan.Domain.Features.Profiles;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PeopleTests
{
    [Theory]
    [InlineData(0.4, 10)]
    [InlineData(14.9, 10)]
    [InlineData(15, 20)]
    [InlineData(94.9, 90)]
    [InlineData(143.2, 140)]
    [InlineData(786, 790)]
    public void ADistanceIsShownInWholeTensOfKilometres(double kilometres, int shown) =>
        Assert.Equal(shown, PeopleRules.ShownDistance(kilometres));

    [Fact]
    public void ThePartsOfTheOrderAddUpToOne() => Assert.Equal(1, PeopleRules.InterestsWeight
        + PeopleRules.IntentsWeight + PeopleRules.AreaWeight + PeopleRules.FreshnessWeight, precision: 10);

    [Fact]
    public void AFilterKeepsEachValueOnce()
    {
        var filter = PeopleFilter.TryCreate(["study", "study", "fitness"], ["music", "music"], "np-kaski-pokhara", 18,
            120, ["nepali"]);
        Assert.NotNull(filter);
        Assert.Equal([Intent.Study, Intent.Fitness], filter.Intents);
        Assert.Equal(["music"], filter.Interests);
        Assert.Equal(["nepali"], filter.Languages);
        Assert.Equal(("np-kaski-pokhara", 18, 120), (filter.AreaCode, filter.MinAge, filter.MaxAge));

        var open = PeopleFilter.TryCreate();
        Assert.NotNull(open);
        Assert.Empty(open.Intents);
        Assert.Null(open.AreaCode);
        Assert.NotNull(PeopleFilter.TryCreate(minAge: 30, maxAge: 30));
        Assert.NotNull(PeopleFilter.TryCreate(minAge: 30));
    }

    [Fact]
    public void AWrongFilterIsRefused()
    {
        Assert.Null(PeopleFilter.TryCreate(intents: ["dating"]));
        Assert.Null(PeopleFilter.TryCreate(intents: ["Study"]));
        Assert.Null(PeopleFilter.TryCreate(interests: ["a b"]));
        Assert.Null(PeopleFilter.TryCreate(interests: Enumerable.Range(0, 11).Select(number => $"i{number}")));
        Assert.Null(PeopleFilter.TryCreate(languages: Enumerable.Range(0, 6).Select(number => $"l{number}")));
        Assert.Null(PeopleFilter.TryCreate(languages: [""]));
        Assert.Null(PeopleFilter.TryCreate(areaCode: "Pokhara"));
        Assert.Null(PeopleFilter.TryCreate(minAge: 17));
        Assert.Null(PeopleFilter.TryCreate(maxAge: 121));
        Assert.Null(PeopleFilter.TryCreate(minAge: 40, maxAge: 30));
    }
}
