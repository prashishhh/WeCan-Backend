using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeclineCommunityMember: a refusal stands for thirty days.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeclineCommunityMemberTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "decline"));
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "decline"));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        Assert.Equal("declined", await CardAsync(bikash.Client, id, "mine"));
        await ConflictAsync(ActAsync(bikash.Client, id, "join"), "request_closed");
        await ConflictAsync(AnswerAsync(asha.Client, id, bikash.Id, "accept"), "request_closed");
        people.Api.Registration.Clock.Advance(CommunityRules.AskAgainAfter);
        using var later = await people.AgainAsync(bikash);
        Assert.Equal("pending", await JoinedAsync(later.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await AssertGuardedAsync(people, client => AnswerAsync(client, Guid.NewGuid(), Guid.NewGuid(), "decline"));
        await AssertNeedsRoleAsync(people, ownerOnly: false, (client, id, other) => AnswerAsync(client, id, other, "decline"));
    }
}
