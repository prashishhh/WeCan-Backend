using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveBannedWord: the word is allowed again, and can come back later.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveBannedWordTests
{
    private const string Removal = BannedWords + "/removal";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        var entry = AddBannedWordTests.NewWord();
        await DecidedAsync(staff.Client, BannedWords, AddBannedWordTests.Entry(entry));
        await DecidedAsync(staff.Client, Removal, AddBannedWordTests.Entry(entry));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        using (var allowed = await SaveAsync(bikash.Client, Answers(("bio", $"I like {entry}."))))
        {
            await OkAsync(allowed);
        }

        await DecidedAsync(staff.Client, BannedWords, AddBannedWordTests.Entry(entry));
        Assert.Equal(3, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE kind IN (12, 13) AND word = $1", entry));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var entry = AddBannedWordTests.NewWord();
        await AssertStaffOnlyAsync(api, client => PostAsync(client, Removal, AddBannedWordTests.Entry(entry)));
        using var staff = await StaffAsync(api);
        await RefusedAsync(staff.Client, Removal, AddBannedWordTests.Entry(entry), HttpStatusCode.NotFound,
            "not_found");
        await RefusedAsync(staff.Client, Removal, AddBannedWordTests.Entry(entry, reason: " "),
            HttpStatusCode.BadRequest, "invalid_input", "reason");
    }
}
