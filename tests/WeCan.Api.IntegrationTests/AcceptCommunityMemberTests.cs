using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AcceptCommunityMember: an admin lets somebody in.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AcceptCommunityMemberTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "accept"));
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "accept"));
        Assert.Equal(["community_accepted"], await ToldAsync(people, bikash.Client, id));
        Assert.Contains(bikash.Id, await PeopleOfAsync(bikash.Client, id));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await JoinedAsync(chandra.Client, id);
        Assert.Contains("community_requested", await ToldAsync(people, bikash.Client, id));
        Assert.Equal([chandra.Id], await PeopleOfAsync(bikash.Client, id, "pending"));
        await DoneAsync(AnswerAsync(bikash.Client, id, chandra.Id, "accept"));
        Assert.DoesNotContain("community_requested", await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => AnswerAsync(client, Guid.NewGuid(), Guid.NewGuid(), "accept"));
        await AssertNeedsRoleAsync(people, ownerOnly: false, (client, id, other) => AnswerAsync(client, id, other, "accept"));
        var asked = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        await NotFoundAsync(AnswerAsync(asha.Client, asked, bikash.Id, "accept"));
        await JoinedAsync(bikash.Client, asked);
        await DoneAsync(ActAsync(bikash.Client, asked, "leave"));
        await ConflictAsync(AnswerAsync(asha.Client, asked, bikash.Id, "accept"), "request_closed");
    }
}
