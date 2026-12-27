using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Searches the whole database for a person whose account was deleted. A new table that keeps something about people fails
/// this test until the deletion covers it, or until this page says why it stays.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeletionTraceTests
{
    [Fact]
    public async Task OnlyKnownRecordsStillNameADeletedAccountAsync()
    {
        var push = new PhonesApi.PushService();
        await using var people = PhonesApi.People(push);
        people.Switches.On.UnionWith(Enum.GetValues<Domain.Features.Discovery.DiscoveryFeature>());
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var word = EveryScreen.NewWord();

        // Bikash uses everything, and others deal with Bikash.
        await PeopleApi.ChangeAsync(bikash, ("bio", $"I enjoy long walks and good coffee, {word}."));
        await PhonesApi.PhoneAsync(bikash.Client, "phone-" + word);
        var chat = await ChatApi.OpenAsync(asha, bikash);
        await ChatApi.WrittenAsync(bikash.Client, chat, $"Hello from {word}");
        await ChatApi.WrittenAsync(asha.Client, chat, "Hello");
        await NowApi.StartedAsync(bikash.Client, ("note", word));
        await NowApi.InvitedAsync(bikash.Client, await NowApi.StartedAsync(asha.Client), word);

        var walk = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("title", word));
        await ActivitiesApi.JoinedAsync(asha.Client, walk);
        var other = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, other);
        await EventsApi.PublishedAsync(people, bikash.Client, ("title", word));
        var gathering = await EventsApi.PublishedAsync(people, asha.Client);
        using (var registered = await EventsApi.RegisterAsync(bikash.Client, gathering))
        {
            Assert.True(registered.IsSuccessStatusCode);
        }

        var community = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, community);
        await CommunityPostsApi.SavedAsync(CommunityPostsApi.PostAsync(bikash.Client, community, word));
        var post = await CommunityPostsApi.SavedAsync(CommunityPostsApi.PostAsync(asha.Client, community));
        await CommunityPostsApi.SavedAsync(CommunityPostsApi.ReplyAsync(bikash.Client, post, word));

        // A community stays for its members, so its own texts do too.
        await CommunitiesApi.OpenedByStaffAsync(people, bikash.Client);
        await OpportunitiesApi.PublishedAsync(people, bikash.Client, ("title", word));
        var listing = await OpportunitiesApi.PublishedAsync(people, asha.Client);
        await OpportunitiesApi.AppliedAsync(bikash.Client, listing, word);
        await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, "activity", other));
        using (var chandra = await people.VisibleAsync())
        {
            await SwipingApi.SavedAsync(bikash.Client, chandra.Id, "not_now");
            await DoneAsync(BlockAsync(bikash.Client, chandra.Id));
        }

        using (var deepa = await people.VisibleAsync())
        {
            await SwipingApi.SavedAsync(bikash.Client, deepa.Id);
            await SwipingApi.SavedAsync(deepa.Client, bikash.Id, "not_now");
        }

        await people.DispatchAsync();
        await people.SendAlertsAsync();

        var username = await people.Api.Registration.ScalarAsync<string>(
            "SELECT username FROM wecan.users WHERE id = $1", bikash.Id);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, bikash.Email);
        await people.DispatchAsync();
        people.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);

        Assert.Equal("username_holds.username", await HoldingAsync(username));
        Assert.Empty(await HoldingAsync(bikash.Email));
        Assert.Empty(await HoldingAsync(word));

        // The bare identifier leads to an account row without a name. It stays where a record needs it: the community that
        // staff hands on, the chat that the other person keeps, the consents, and the sessions and security events until
        // their own cleanup removes them.
        Assert.Equal("""
            communities.former_owner_id communities.founder_id conversations.pair openiddict_authorizations.subject
            openiddict_tokens.subject user_consents.user_id user_security_events.user_id user_sessions.user_id users.id
            """.ReplaceLineEndings(" "),
            (await HoldingAsync(bikash.Id.ToString())).Replace("conversations.low_id", "conversations.pair", StringComparison.Ordinal)
                .Replace("conversations.high_id", "conversations.pair", StringComparison.Ordinal));
    }

    /// <summary>The columns of all tables in which a text stands, as "table.column", with a space between them.</summary>
    private static Task<string> HoldingAsync(string text) => StaffApi.OwnerScalarAsync<string>("""
        SELECT coalesce(string_agg(c.table_name || '.' || c.column_name, ' ' ORDER BY c.table_name, c.column_name), '')
        FROM information_schema.columns c
        JOIN information_schema.tables t USING (table_schema, table_name)
        WHERE c.table_schema = 'wecan' AND t.table_type = 'BASE TABLE'
          AND c.data_type NOT IN ('boolean', 'smallint', 'integer', 'bigint', 'timestamp with time zone', 'date')
          AND (xpath('/row/found/text()', query_to_xml(format(
                   'SELECT EXISTS (SELECT FROM %I.%I WHERE position(lower(%L) IN lower(%I::text)) > 0) AS found',
                   c.table_schema, c.table_name, $1, c.column_name), false, true, '')))[1]::text = 'true'
        """, text);
}
