using System.Net;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ApplyToOpportunity: one application for each person and listing, with a daily limit.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ApplyToOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.Null((await OpenedAsync(bikash.Client, id))["application"]);

        // An app that sends it twice, even at once, has one application, and the first words stay.
        var answers = await Task.WhenAll(ApplyAsync(bikash.Client, id, " Namaste\r\nI take photos "),
            ApplyAsync(bikash.Client, id, " Namaste\r\nI take photos "));
        Array.ForEach(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        var application = await AppliedAsync(bikash.Client, id, "Other words");
        var item = Assert.Single(await ItemsAsync(ApplicationsAsync(asha.Client, id)))!;
        Assert.Equal(application, item["applicationId"]!.GetValue<Guid>());
        Assert.Equal("Namaste\nI take photos", item["introduction"]!.GetValue<string>());
        Assert.Equal(bikash.Id, item["person"]!["userId"]!.GetValue<Guid>());
        Assert.NotNull(item["person"]!["username"]);

        // The publisher is told once, however many apply.
        await AppliedAsync(chandra.Client, id);
        Assert.Equal(["application_received"], await ToldAsync(people, asha.Client, id));
        var own = (await OpenedAsync(bikash.Client, id))["application"]!;
        Assert.Equal((application, "pending"),
            (own["applicationId"]!.GetValue<Guid>(), own["status"]!.GetValue<string>()));
        Assert.Null(own["conversationId"]);
        Assert.Null((await OpenedAsync(asha.Client, id))["application"]);
    }

    [Fact]
    public async Task TheDailyLimitHoldsAgainstSeveralAtOnceAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // The older applications are stored directly, because each listing would need a publisher with a free day.
        var first = await PublishedAsync(people, asha.Client);
        var second = await PublishedAsync(people, asha.Client);
        await StaffApi.OwnerAsync("""
            WITH listings AS (
                INSERT INTO wecan.opportunities (id, publisher_id, title, description, category_code, arrangement,
                                                 created_at, updated_at)
                SELECT gen_random_uuid(), $1, 'Older', 'Older', 'study', 2, $3, $3 FROM generate_series(1, $4)
                RETURNING id)
            INSERT INTO wecan.opportunity_applications (id, opportunity_id, applicant_id, title, introduction, applied_at)
            SELECT gen_random_uuid(), id, $2, 'Older', 'Hello', $3 FROM listings
            """, asha.Id, bikash.Id, people.Api.Registration.Clock.GetUtcNow(), OpportunityRules.AppliedPerWindow - 1);
        var answers = await Task.WhenAll(ApplyAsync(bikash.Client, first), ApplyAsync(bikash.Client, second));
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        var refused = answers.Single(answer => answer.StatusCode != HttpStatusCode.OK);
        await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(TimeSpan.FromHours(24), refused.Headers.RetryAfter!.Delta);
        Array.ForEach(answers, answer => answer.Dispose());
    }

    [Fact]
    public async Task AListingThatTakesNobodySaysWhyAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await UpdatedAsync(asha.Client, id, ("title", "Another text"));
        await ConflictAsync(ApplyAsync(bikash.Client, id), "waiting_for_check");
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await ConflictAsync(ApplyAsync(bikash.Client, id), "listing_closed");

        // The time counts, also before the job that ends it runs.
        var clock = people.Api.Registration.Clock;
        var soon = await PublishedAsync(people, asha.Client, ("deadline", clock.GetUtcNow().AddMinutes(5)));
        clock.Advance(TimeSpan.FromMinutes(5));
        await ConflictAsync(ApplyAsync(bikash.Client, soon), "listing_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => ApplyAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var newcomer = await people.HiddenAsync();

        var id = await PublishedAsync(people, asha.Client);
        foreach (var words in new[] { null, " ", new string('a', 201), "a\0b" })
        {
            await RefusedAsync(ApplyAsync(bikash.Client, id, words), HttpStatusCode.BadRequest, "invalid_input");
        }

        await RefusedAsync(ApplyAsync(bikash.Client, id, "You muji"), HttpStatusCode.BadRequest, "text_not_allowed");
        await ConflictAsync(ApplyAsync(newcomer.Client, id), "profile_incomplete");
        await NotFoundAsync(ApplyAsync(asha.Client, id));
        await NotFoundAsync(ApplyAsync(bikash.Client, await DraftedAsync(asha.Client)));
        await people.Api.Registration.ExecuteAsync(
            "UPDATE wecan.discovery_profiles SET visible_since = NULL, consent_document_id = NULL WHERE user_id = $1", bikash.Id);
        await ConflictAsync(ApplyAsync(bikash.Client, id), "profile_hidden");
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await NotFoundAsync(ApplyAsync(bikash.Client, id));
        Assert.Empty(await ReceivedAsync(asha.Client, id));
    }
}
