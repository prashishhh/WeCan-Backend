using WeCan.Application.Features.Profiles.ChangeDiscoveryVisibility;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Profiles.GetDiscoveryProfile;
using WeCan.Application.Features.Profiles.ListActivityCategories;
using WeCan.Application.Features.Profiles.ListInterests;
using WeCan.Application.Features.Profiles.ListLanguages;
using WeCan.Application.Features.Profiles.SaveDiscoveryProfile;
using WeCan.Application.Features.Profiles.SearchAreas;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Profiles;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class DiscoveryProfileHandlerTests
{
    private const string GoodBio = "I enjoy trekking and good coffee.";
    private static readonly Guid Account = Guid.Parse("e6f7a8b9-c0d1-4e2f-8a3b-4c5d6e7f8a15");
    private static readonly CallerIdentity Caller = new CallerIdentity.Account(Account, Guid.NewGuid());
    private static readonly CallerIdentity Outsider = new CallerIdentity.External("https://id.example.invalid", "a");
    private static readonly SaveDiscoveryProfileCommand Good =
        new(["study", "friendship"], ["coffee-and-tea"], "np-kaski-pokhara", GoodBio, ["nepali"], ShowAge: true);

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Filter : IPublicTextFilter
    {
        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) =>
            Task.FromResult(!text.Contains("banned", StringComparison.Ordinal));
    }

    private sealed class Profiles : IDiscoveryProfiles
    {
        public DiscoveryProfileState? State { get; set; } =
            new([Intent.Study], [], null, GoodBio, [], false, 30, false, false, null);

        public ProfileSave? Save { get; set; }

        public VisibilityChange Change { get; set; } = new VisibilityChange.Done();

        public List<DiscoveryProfileAnswers> Saves { get; } = [];

        public List<string> Changes { get; } = [];

        public Task<DiscoveryProfileState?> ReadAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(State);

        public Task<ProfileSave> SaveAsync(Guid userId, DiscoveryProfileAnswers answers, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Saves.Add(answers);
            return Task.FromResult(Save ?? new ProfileSave.Saved(State!));
        }

        public Task<VisibilityChange> ShowAsync(Guid userId, Guid consentDocumentId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Changes.Add("show");
            return Task.FromResult(Change);
        }

        public Task<VisibilityChange> HideAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Changes.Add("hide");
            return Task.FromResult(Change);
        }
    }

    private sealed class Lists(bool eligible) : IChoiceLists
    {
        public Task<IReadOnlyList<Choice>?> InterestsAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Choice>?>(eligible ? [new Choice("art", "Art", "कला")] : null);

        public Task<IReadOnlyList<Choice>?> LanguagesAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Choice>?>(eligible ? [new Choice("nepali", "Nepali", "नेपाली")] : null);

        public Task<IReadOnlyList<Choice>?> ActivityCategoriesAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Choice>?>(eligible ? [new Choice("music", "Music", "सङ्गीत")] : null);

        public Task<IReadOnlyList<AreaChoice>?> SearchAreasAsync(Guid userId, AreaQuery query,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AreaChoice>?>(eligible ? [] : null);
    }

    private static Task<SaveDiscoveryProfileResult> SaveAsync(Profiles profiles, SaveDiscoveryProfileCommand command,
        CallerIdentity? caller = null) =>
        new SaveDiscoveryProfileHandler(new CurrentCaller(caller ?? Caller), profiles, new Filter(),
            new RegistrationFakes.Clock()).HandleAsync(command, CancellationToken.None);

    private static Task<ChangeDiscoveryVisibilityResult> ChangeAsync(Profiles profiles, bool visible, Guid? document,
        CallerIdentity? caller = null) =>
        new ChangeDiscoveryVisibilityHandler(new CurrentCaller(caller ?? Caller), profiles,
            new RegistrationFakes.Clock()).HandleAsync(visible, document, CancellationToken.None);

    [Fact]
    public async Task ReadingNamesWhatIsMissingAsync()
    {
        var handler = (CallerIdentity caller, Profiles profiles) => new GetDiscoveryProfileHandler(
            new CurrentCaller(caller), profiles).HandleAsync(CancellationToken.None);

        var found = Assert.IsType<GetDiscoveryProfileResult.Found>(await handler(Caller, new Profiles()));
        Assert.Equal(["study"], found.Profile.Intents);
        Assert.Equal(["interests", "area", "photo"], found.Profile.Missing);

        Assert.IsType<GetDiscoveryProfileResult.NotEligible>(
            await handler(Caller, new Profiles { State = null }));
        Assert.IsType<GetDiscoveryProfileResult.Forbidden>(await handler(Outsider, new Profiles()));
    }

    [Fact]
    public async Task GoodAnswersAreSavedAndAnEmptyBioIsAnOpenQuestionAsync()
    {
        var profiles = new Profiles();

        Assert.IsType<SaveDiscoveryProfileResult.Saved>(await SaveAsync(profiles, Good));
        Assert.IsType<SaveDiscoveryProfileResult.Saved>(await SaveAsync(profiles,
            new SaveDiscoveryProfileCommand([], [], null, "  ", [], ShowAge: false)));

        Assert.Equal([Intent.Study, Intent.Friendship], profiles.Saves[0].Intents);
        Assert.Equal(GoodBio, profiles.Saves[0].Bio!.Value);
        Assert.True(profiles.Saves[0].ShowAge);
        Assert.Null(profiles.Saves[1].Bio);
        Assert.Empty(profiles.Saves[1].Intents);
    }

    [Fact]
    public async Task BadAnswersNeverReachTheDatabaseAsync()
    {
        var profiles = new Profiles();
        var many = Enumerable.Range(0, 11).Select(i => $"i{i}").ToArray();

        foreach (var intents in new string?[]?[] { null, ["dating"], ["study", "study"], [null], many })
        {
            Assert.IsType<SaveDiscoveryProfileResult.InvalidIntents>(
                await SaveAsync(profiles, Good with { Intents = intents }));
        }

        foreach (var interests in new string?[]?[] { null, ["art", "art"], [null], ["Art"], ["a\0"], many })
        {
            Assert.IsType<SaveDiscoveryProfileResult.InvalidInterests>(
                await SaveAsync(profiles, Good with { Interests = interests }));
        }

        foreach (var languages in new string?[]?[] { null, ["nepali", "nepali"], many[..6] })
        {
            Assert.IsType<SaveDiscoveryProfileResult.InvalidLanguages>(
                await SaveAsync(profiles, Good with { Languages = languages }));
        }

        Assert.IsType<SaveDiscoveryProfileResult.InvalidArea>(await SaveAsync(profiles, Good with { AreaCode = "" }));
        Assert.IsType<SaveDiscoveryProfileResult.InvalidBio>(await SaveAsync(profiles, Good with { Bio = "Short" }));
        Assert.IsType<SaveDiscoveryProfileResult.ContactDetails>(
            await SaveAsync(profiles, Good with { Bio = GoodBio + " 9841234567" }));
        Assert.IsType<SaveDiscoveryProfileResult.TextNotAllowed>(
            await SaveAsync(profiles, Good with { Bio = GoodBio + " banned" }));
        Assert.IsType<SaveDiscoveryProfileResult.Forbidden>(await SaveAsync(profiles, Good, Outsider));
        Assert.Empty(profiles.Saves);
    }

    [Fact]
    public async Task SaveOutcomesAreMappedAsync()
    {
        var outcome = (ProfileSave save) => SaveAsync(new Profiles { Save = save }, Good);

        Assert.IsType<SaveDiscoveryProfileResult.InvalidInterests>(
            await outcome(new ProfileSave.UnknownChoice(ChoiceField.Interests)));
        Assert.IsType<SaveDiscoveryProfileResult.InvalidArea>(
            await outcome(new ProfileSave.UnknownChoice(ChoiceField.Area)));
        Assert.IsType<SaveDiscoveryProfileResult.InvalidLanguages>(
            await outcome(new ProfileSave.UnknownChoice(ChoiceField.Languages)));
        Assert.IsType<SaveDiscoveryProfileResult.NotEligible>(await outcome(new ProfileSave.NotEligible()));
        Assert.Equal(["bio"], Assert.IsType<SaveDiscoveryProfileResult.Incomplete>(
            await outcome(new ProfileSave.Incomplete([ProfileField.Bio]))).Missing);
    }

    [Fact]
    public async Task AppearingNeedsTheAcceptedDocumentAndHidingDoesNotAsync()
    {
        var profiles = new Profiles();

        Assert.IsType<ChangeDiscoveryVisibilityResult.ConsentRequired>(await ChangeAsync(profiles, true, null));
        Assert.IsType<ChangeDiscoveryVisibilityResult.Forbidden>(
            await ChangeAsync(profiles, true, Guid.NewGuid(), Outsider));
        Assert.Empty(profiles.Changes);

        Assert.True(Assert.IsType<ChangeDiscoveryVisibilityResult.Changed>(
            await ChangeAsync(profiles, true, Guid.NewGuid())).Visible);
        Assert.False(Assert.IsType<ChangeDiscoveryVisibilityResult.Changed>(
            await ChangeAsync(profiles, false, null)).Visible);
        Assert.Equal(["show", "hide"], profiles.Changes);
    }

    [Fact]
    public async Task VisibilityOutcomesAreMappedAsync()
    {
        var outcome = (VisibilityChange change) =>
            ChangeAsync(new Profiles { Change = change }, true, Guid.NewGuid());

        Assert.Equal(["area", "photo"], Assert.IsType<ChangeDiscoveryVisibilityResult.Incomplete>(
            await outcome(new VisibilityChange.Incomplete([ProfileField.Area, ProfileField.Photo]))).Missing);
        Assert.IsType<ChangeDiscoveryVisibilityResult.ConsentOutdated>(
            await outcome(new VisibilityChange.ConsentOutdated()));
        Assert.IsType<ChangeDiscoveryVisibilityResult.ConsentUnavailable>(
            await outcome(new VisibilityChange.ConsentUnavailable()));
        Assert.IsType<ChangeDiscoveryVisibilityResult.NotEligible>(await outcome(new VisibilityChange.NotEligible()));
    }

    [Fact]
    public async Task ListsNeedAnAccountThatMayUseDiscoveryAsync()
    {
        var caller = new CurrentCaller(Caller);
        var outsider = new CurrentCaller(Outsider);
        var none = CancellationToken.None;

        Assert.Single(Assert.IsType<ListInterestsResult.Found>(
            await new ListInterestsHandler(caller, new Lists(true)).HandleAsync(none)).Items);
        Assert.IsType<ListInterestsResult.NotEligible>(
            await new ListInterestsHandler(caller, new Lists(false)).HandleAsync(none));
        Assert.IsType<ListInterestsResult.Forbidden>(
            await new ListInterestsHandler(outsider, new Lists(true)).HandleAsync(none));

        Assert.Single(Assert.IsType<ListLanguagesResult.Found>(
            await new ListLanguagesHandler(caller, new Lists(true)).HandleAsync(none)).Items);
        Assert.IsType<ListLanguagesResult.NotEligible>(
            await new ListLanguagesHandler(caller, new Lists(false)).HandleAsync(none));
        Assert.IsType<ListLanguagesResult.Forbidden>(
            await new ListLanguagesHandler(outsider, new Lists(true)).HandleAsync(none));

        Assert.Single(Assert.IsType<ListActivityCategoriesResult.Found>(
            await new ListActivityCategoriesHandler(caller, new Lists(true)).HandleAsync(none)).Items);
        Assert.IsType<ListActivityCategoriesResult.NotEligible>(
            await new ListActivityCategoriesHandler(caller, new Lists(false)).HandleAsync(none));
        Assert.IsType<ListActivityCategoriesResult.Forbidden>(
            await new ListActivityCategoriesHandler(outsider, new Lists(true)).HandleAsync(none));

        Assert.IsType<SearchAreasResult.Found>(
            await new SearchAreasHandler(caller, new Lists(true)).HandleAsync("pokhara", none));
        Assert.IsType<SearchAreasResult.Invalid>(
            await new SearchAreasHandler(caller, new Lists(true)).HandleAsync("p", none));
        Assert.IsType<SearchAreasResult.NotEligible>(
            await new SearchAreasHandler(caller, new Lists(false)).HandleAsync("pokhara", none));
        Assert.IsType<SearchAreasResult.Forbidden>(
            await new SearchAreasHandler(outsider, new Lists(true)).HandleAsync("pokhara", none));
    }
}
