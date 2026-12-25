using Xunit;
using static WeCan.Api.IntegrationTests.CoversApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveCommunityCover: an admin takes away what the owner added, and a member cannot.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveCommunityCoverTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        await DoneAsync(CommunitiesApi.RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await ApproveAsync(staff, await SentAsync(asha.Client, CommunityCover(id)));
        await RefuseAsync(staff, await SentAsync(asha.Client, CommunityCover(id)));
        Assert.Equal(["shown", "refused unclear"], Covers(await CommunitiesApi.OpenedAsync(bikash.Client, id)));
        Assert.Contains("community_cover_refused", await ActivitiesApi.ToldAsync(people, asha.Client, id));

        await DoneAsync(RemoveAsync(bikash.Client, CommunityCover(id)));
        await DoneAsync(RemoveAsync(bikash.Client, CommunityCover(id)));
        Assert.Empty(Covers(await CommunitiesApi.OpenedAsync(asha.Client, id)));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await CommunitiesApi.AssertGuardedAsync(people, client => RemoveAsync(client, CommunityCover(Guid.NewGuid())));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await ApproveAsync(staff, await SentAsync(asha.Client, CommunityCover(id)));
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        await CommunitiesApi.RoleRequiredAsync(RemoveAsync(bikash.Client, CommunityCover(id)));
        Assert.Equal(["shown"], Covers(await CommunitiesApi.OpenedAsync(bikash.Client, id)));
        await DoneAsync(CommunitiesApi.ActAsync(asha.Client, id, "close"));
        await CommunitiesApi.ConflictAsync(RemoveAsync(asha.Client, CommunityCover(id)), "community_closed");
    }
}
