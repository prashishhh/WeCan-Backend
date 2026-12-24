using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListOpportunityApplications: for the publisher only, in pages.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListOpportunityApplicationsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.Empty(await ReceivedAsync(asha.Client, id));
        var first = await AppliedAsync(bikash.Client, id);
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await AppliedAsync(chandra.Client, id);
        Assert.Equal([second, first], await ReceivedAsync(asha.Client, id));

        using var response = await ApplicationsAsync(asha.Client, id, "?limit=1");
        var page = await AccountNamesApi.OkAsync(response);
        var cursor = page["nextCursor"]!.GetValue<string>();
        var rest = Assert.Single(await ItemsAsync(ApplicationsAsync(asha.Client, id, $"?limit=1&cursor={cursor}")))!;
        Assert.Equal(first, rest["applicationId"]!.GetValue<Guid>());

        // Someone who hides afterwards keeps the application, but shows only the display name.
        await people.Api.Registration.ExecuteAsync(
            "UPDATE wecan.discovery_profiles SET visible_since = NULL, consent_document_id = NULL WHERE user_id = $1", chandra.Id);
        var hidden = (await ItemsAsync(ApplicationsAsync(asha.Client, id)))[0]!["person"]!;
        Assert.NotNull(hidden["displayName"]);
        Assert.Null(hidden["username"]);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => ApplicationsAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await AppliedAsync(bikash.Client, id);
        await NotFoundAsync(ApplicationsAsync(bikash.Client, id));
        foreach (var query in new[] { "?status=withdrawn", "?limit=51", "?cursor=x" })
        {
            await RefusedAsync(ApplicationsAsync(asha.Client, id, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
