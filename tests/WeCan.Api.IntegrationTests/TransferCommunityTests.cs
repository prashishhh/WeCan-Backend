using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>TransferCommunity: one owner goes down and one comes up, together.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class TransferCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await JoinedAsync(chandra.Client, id);

        // Two at once cannot make two owners: the second caller is an admin by then.
        var answers = await Task.WhenAll(TransferAsync(asha.Client, id, bikash.Id), TransferAsync(asha.Client, id, chandra.Id));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Forbidden], answers.Select(answer => answer.StatusCode).Order());
        var owner = answers[0].StatusCode == HttpStatusCode.NoContent ? bikash : chandra;
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("owner", await CardAsync(owner.Client, id, "role"));
        Assert.Equal("admin", await CardAsync(asha.Client, id, "role"));
        Assert.Contains("community_role_changed", await ToldAsync(people, owner.Client, id));
        Assert.Equal(owner.Id, (await OpenedAsync(asha.Client, id))["owner"]!["userId"]!.GetValue<Guid>());
        await DoneAsync(ActAsync(asha.Client, id, "leave"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => TransferAsync(client, Guid.NewGuid(), Guid.NewGuid()));
        await AssertNeedsRoleAsync(people, ownerOnly: true, TransferAsync);
        var id = await OpenedByStaffAsync(people, asha.Client);
        await NotFoundAsync(TransferAsync(asha.Client, id, bikash.Id));
    }
}
