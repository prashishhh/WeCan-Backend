using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// One set of checks for every list, page, search and link of Discovery: whoever is blocked, away or gone appears nowhere.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class VisibilityTests
{
    private const string Area = "np-manang-chame";

    [Theory]
    [InlineData("blocked by the viewer")]
    [InlineData("blocked the viewer")]
    [InlineData("suspended")]
    [InlineData("banned")]
    [InlineData("deactivated")]
    [InlineData("waits for deletion")]
    [InlineData("deleted")]
    [InlineData("without a birth date")]
    [InlineData("under 18")]
    public async Task NothingOfThemIsLeftAnywhereAsync(string state)
    {
        await using var people = DiscoveryApi.People();
        using var asha = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        var word = EveryScreen.NewWord();

        // Everything a person can publish or send, and what the viewer keeps of it.
        var activity = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("title", word), ("areaCode", Area));
        var gathering = await EventsApi.PublishedAsync(people, bikash.Client, ("title", word), ("areaCode", Area));
        var listing = await OpportunitiesApi.PublishedAsync(people, bikash.Client, ("title", word), ("areaCode", Area));
        var session = await NowApi.StartedAsync(bikash.Client);
        var invitation = await NowApi.InvitedAsync(bikash.Client, await NowApi.StartedAsync(asha.Client));
        await SentAsync(bikash.Client, asha.Id);
        await people.DispatchAsync();
        foreach (var (type, id) in new[]
                 {
                     ("activity", activity), ("event", gathering), ("opportunity", listing)
                 })
        {
            await DoneAsync(SavedItemsApi.SaveAsync(asha.Client, type, id));
        }

        var none = Guid.NewGuid();
        var screens = new EveryScreen(people, word, Area)
        {
            Ids =
            {
                ["activityId"] = activity, ["eventId"] = gathering, ["opportunityId"] = listing,
                ["userId"] = bikash.Id, ["communityId"] = none, ["conversationId"] = none, ["placeId"] = none,
                ["postId"] = none, ["sessionId"] = session, ["invitationId"] = invitation
            }
        };
        object[] traces = [bikash.Id, activity, gathering, listing, session, word];
        Assert.Equal([
            "BrowseActivities", "BrowseEvents", "BrowseNowSessions", "BrowseOpportunities", "BrowsePeople",
            "GetActivity", "GetDiscoveryHome", "GetEvent", "GetNowInvitation", "GetNowSession", "GetOpportunity",
            "GetPerson", "ListConnectionRequests", "ListNotifications", "ListNowInvitations", "ListSavedItems", "SearchDiscovery"
        ], await screens.ShowingAsync(asha.Client, traces));

        var viewer = await ChangeAsync(people, asha, bikash, state);
        string[] own = state == "blocked by the viewer" ? ["ListBlocks", "ListSavedItems"] : ["ListSavedItems"];
        Assert.Equal(own, await screens.ShowingAsync(viewer.Client, traces));
        await AssertSavedAreEmptyAsync(viewer.Client, 3);
    }

    [Fact]
    public async Task APastMemberSeesNothingOfTheGroupAsync()
    {
        await using var people = DiscoveryApi.People();
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        using var member = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        using var left = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        var word = EveryScreen.NewWord();
        var activity = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("areaCode", Area),
            ("meetingPlace", $"Gate {word}"));
        await ActivitiesApi.JoinedAsync(member.Client, activity);
        await ActivitiesApi.JoinedAsync(left.Client, activity);
        var chat = await ActivitiesApi.ChatOfAsync(bikash.Client, activity);
        await ChatApi.WrittenAsync(bikash.Client, chat, $"Bring water, {word}");
        await people.DispatchAsync();

        var none = Guid.NewGuid();
        var screens = new EveryScreen(people, word, Area)
        {
            Ids =
            {
                ["activityId"] = activity, ["eventId"] = none, ["opportunityId"] = none, ["userId"] = none,
                ["communityId"] = none, ["conversationId"] = chat, ["placeId"] = none, ["postId"] = none,
                ["sessionId"] = none, ["invitationId"] = none
            }
        };
        object[] traces = [chat, word];
        string[] seen = ["GetActivity", "GetConversation", "ListConversations", "ListNotifications", "ReadMessages"];
        Assert.Superset(seen.ToHashSet(), (await screens.ShowingAsync(member.Client, traces)).ToHashSet());
        Assert.Superset(seen.ToHashSet(), (await screens.ShowingAsync(left.Client, traces)).ToHashSet());

        // One is removed and the other leaves. Neither the chat nor the meeting place is left on any screen.
        await DoneAsync(ActivitiesApi.DecideAsync(bikash.Client, activity, member.Id, "remove"));
        await DoneAsync(ActivitiesApi.ActAsync(left.Client, activity, "leave"));
        await people.DispatchAsync();
        Assert.Empty(await screens.ShowingAsync(member.Client, traces));
        Assert.Empty(await screens.ShowingAsync(left.Client, traces));
    }

    [Fact]
    public async Task AWarningIsSeenByNobodyElseAndHidesNothingAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        var word = EveryScreen.NewWord();
        var activity = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("title", word), ("areaCode", Area));
        var none = Guid.NewGuid();
        var screens = new EveryScreen(people, word, Area)
        {
            Ids =
            {
                ["activityId"] = activity, ["eventId"] = none, ["opportunityId"] = none, ["userId"] = bikash.Id,
                ["communityId"] = none, ["conversationId"] = none, ["placeId"] = none, ["postId"] = none,
                ["sessionId"] = none, ["invitationId"] = none
            }
        };
        object[] traces = [bikash.Id, activity];
        var before = await screens.ShowingAsync(asha.Client, traces);
        Assert.Contains("GetPerson", before);

        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Account(bikash.Id, "/warnings"),
            ModerationApi.Decision());
        await people.DispatchAsync();
        Assert.Equal(before, await screens.ShowingAsync(asha.Client, traces));
        Assert.Empty(await screens.ShowingAsync(asha.Client, "warning", ModerationApi.Why));
        Assert.Equal(["ListNotifications"], await screens.ShowingAsync(bikash.Client, "warning"));
    }

    /// <summary>What a person saved stays in their list as a type and an identifier, and says nothing else.</summary>
    private static async Task AssertSavedAreEmptyAsync(HttpClient client, int count)
    {
        var saved = await ItemsAsync(SavedItemsApi.ListAsync(client));
        Assert.Equal(count, saved.Count);
        Assert.All(saved, item => Assert.Null(item!["title"]));
    }

    private static async Task<Member> ChangeAsync(ConnectionsApi people, Member viewer, Member person, string state)
    {
        switch (state)
        {
            case "blocked by the viewer":
                await DoneAsync(BlockAsync(viewer.Client, person.Id));
                break;
            case "blocked the viewer":
                await DoneAsync(BlockAsync(person.Client, viewer.Id));
                break;
            case "suspended":
                using (var staff = await StaffApi.StaffAsync(people.Api))
                {
                    await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Account(person.Id, "/suspension"),
                        ModerationApi.Suspension());
                }

                break;
            case "banned":
                using (var manager = await StaffApi.ManagerAsync(people.Api))
                {
                    await ModerationApi.DecidedAsync(manager.Client, ModerationApi.Account(person.Id, "/ban"),
                        ModerationApi.Decision());
                }

                break;
            case "deactivated":
                await AccountDeactivationApi.DeactivatedAsync(people.Api.Registration, person.Email);
                break;
            case "waits for deletion":
                await AccountDeletionApi.ScheduleAsync(people.Api.Registration, person.Email);
                break;
            case "deleted":
                await AccountDeletionApi.ScheduleAsync(people.Api.Registration, person.Email);
                people.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
                await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
                Assert.Equal(5, await AccountDeletionApi.StatusAsync(people.Api.Registration, person.Id));
                return await people.AgainAsync(viewer);
            case "without a birth date":
                await people.Api.Registration.ExecuteAsync(
                    "UPDATE wecan.user_profiles SET date_of_birth = NULL WHERE user_id = $1", person.Id);
                break;
            case "under 18":
                await people.Api.Registration.ExecuteAsync(
                    "UPDATE wecan.user_profiles SET date_of_birth = current_date - 6000 WHERE user_id = $1", person.Id);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state));
        }

        return viewer;
    }

    [Fact]
    public async Task SomebodyWhoHidesLeavesPeopleAndNowAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        var session = await NowApi.StartedAsync(bikash.Client);
        using var hidden = await DiscoveryProfileApi.VisibilityAsync(bikash.Client, visible: false);
        await AccountNamesApi.OkAsync(hidden);

        Assert.DoesNotContain(bikash.Id, await PeopleApi.FoundAsync(asha.Client, $"?area={Area}"));
        await RefusedAsync(PeopleApi.OpenAsync(asha.Client, bikash.Id), HttpStatusCode.NotFound, "not_found");
        Assert.DoesNotContain(session, await NowApi.SeenAsync(asha.Client));
    }

    [Fact]
    public async Task WhatIsForMembersStaysWithMembersAsync()
    {
        await using var places = await PlacesApi.StartAsync();
        var people = places.People;
        people.Switches.On.UnionWith(Enum.GetValues<DiscoveryFeature>());
        await places.RefreshAsync(PlacesApi.Cafe(1));
        var place = await PlacesApi.IdAsync(1);
        const string City = "np-kathmandu-kathmandu";
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", City));
        using var member = await PeopleApi.PersonAsync(people, ("areaCode", City));
        using var stranger = await PeopleApi.PersonAsync(people, ("areaCode", City));
        var word = EveryScreen.NewWord();

        var community = await CommunitiesApi.OpenedByStaffAsync(people, bikash.Client, ("areaCode", City),
            ("visibility", "private"), ("joining", "approval"));
        await CommunitiesApi.JoinedAsync(member.Client, community);
        await DoneAsync(CommunitiesApi.AnswerAsync(bikash.Client, community, member.Id, "accept"));
        var activity = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("title", word), ("areaCode", City),
            ("communityId", community), ("visibility", "community"), ("placeId", place), ("meetingPlace", null),
            ("placeShownTo", "everyone"));
        var gathering = await EventsApi.PublishedAsync(people, bikash.Client, ("title", word), ("areaCode", City),
            ("communityId", community), ("visibility", "community"), ("placeId", place), ("venue", null));
        var post = await CommunityPostsApi.SavedAsync(CommunityPostsApi.PostAsync(bikash.Client, community, word));
        await people.DispatchAsync();
        await DoneAsync(SavedItemsApi.SaveAsync(member.Client, "activity", activity));
        await DoneAsync(SavedItemsApi.SaveAsync(member.Client, "event", gathering));

        var none = Guid.NewGuid();
        var screens = new EveryScreen(people, word, City)
        {
            Ids =
            {
                ["activityId"] = activity, ["eventId"] = gathering, ["opportunityId"] = none, ["userId"] = none,
                ["communityId"] = community, ["conversationId"] = none, ["placeId"] = place, ["postId"] = post,
                ["sessionId"] = none, ["invitationId"] = none
            }
        };
        object[] traces = [activity, gathering, post, word];
        Assert.Empty(await screens.ShowingAsync(stranger.Client, traces));
        Assert.Empty(await ActivitiesApi.SeenAsync(stranger.Client, $"?community={community}"));
        Assert.Empty(await EventsApi.SeenAsync(stranger.Client, $"?community={community}"));
        Assert.Empty(await ActivitiesApi.SeenAsync(stranger.Client, $"?place={place}"));
        Assert.Empty(await EventsApi.SeenAsync(stranger.Client, $"?place={place}"));
        await RefusedAsync(CommunitiesApi.MembersAsync(stranger.Client, community, "?status=accepted"), HttpStatusCode.Forbidden,
            "role_required");

        // The member sees them, and nothing of them is left after being removed, also not in what was saved.
        var seen = await screens.ShowingAsync(member.Client, traces);
        Assert.Superset(new HashSet<string>
        {
            "GetActivity", "GetEvent", "GetCommunityPost", "ListCommunityPosts", "ListSavedItems"
        }, seen.ToHashSet());
        await DoneAsync(CommunitiesApi.RemoveAsync(bikash.Client, community, member.Id));
        Assert.Equal(["ListSavedItems"], await screens.ShowingAsync(member.Client, traces));
        await AssertSavedAreEmptyAsync(member.Client, 2);
    }
}
