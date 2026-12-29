using WeCan.Application.Features.Users.AccountNames;
using WeCan.Application.Features.Users.ChangeDisplayName;
using WeCan.Application.Features.Users.ChangeUsername;
using WeCan.Application.Features.Users.CheckNewUsername;
using WeCan.Application.Features.Users.GetAccountNames;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class AccountNamesHandlerTests
{
    private static readonly Guid Account = Guid.Parse("e6f7a8b9-c0d1-4e2f-8a3b-4c5d6e7f8a14");
    private static readonly CallerIdentity Caller = new CallerIdentity.Account(Account, Guid.NewGuid());
    private static readonly CallerIdentity Outsider = new CallerIdentity.External("https://id.example.invalid", "a");

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Names : IAccountNames
    {
        public AccountNamesState? State { get; set; } = new("Asha", "asha", null, null);

        public NameChange Outcome { get; set; } = new NameChange.Saved("saved", RegistrationFakes.Now);

        public List<(string Kind, string Value)> Changes { get; } = [];

        public Task<AccountNamesState?> ReadAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(State);

        public UsernameCheck? Check { get; set; } = UsernameCheck.Free;

        public List<string> Checks { get; } = [];

        public Task<UsernameCheck?> CheckUsernameAsync(Guid userId, string username, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Checks.Add(username);
            return Task.FromResult(Check);
        }

        public Task<NameChange> ChangeDisplayNameAsync(Guid userId, string displayName, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Changes.Add(("display", displayName));
            return Task.FromResult(Outcome);
        }

        public Task<NameChange> ChangeUsernameAsync(Guid userId, string username, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Changes.Add(("username", username));
            return Task.FromResult(Outcome);
        }
    }

    [Fact]
    public async Task ReadingShowsWhenEachNameMayChangeAsync()
    {
        var names = new Names
        {
            State = new AccountNamesState("Asha", "asha", RegistrationFakes.Now - TimeSpan.FromDays(20),
                RegistrationFakes.Now - TimeSpan.FromDays(20)),
        };

        var result = await new GetAccountNamesHandler(new CurrentCaller(Caller), names, new RegistrationFakes.Clock())
            .HandleAsync(CancellationToken.None);

        var found = Assert.IsType<GetAccountNamesResult.Found>(result);
        Assert.Null(found.DisplayNameChangeableAt);
        Assert.Equal(RegistrationFakes.Now + TimeSpan.FromDays(10), found.UsernameChangeableAt);
    }

    [Fact]
    public async Task ReadingNeedsAnActiveWeCanAccountAsync()
    {
        Assert.IsType<GetAccountNamesResult.Forbidden>(await new GetAccountNamesHandler(new CurrentCaller(Outsider),
            new Names(), new RegistrationFakes.Clock()).HandleAsync(CancellationToken.None));
        Assert.IsType<GetAccountNamesResult.Forbidden>(await new GetAccountNamesHandler(new CurrentCaller(Caller),
            new Names { State = null }, new RegistrationFakes.Clock()).HandleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ADisplayNameIsTrimmedBeforeSavingAsync()
    {
        var names = new Names { Outcome = new NameChange.Saved("Asha", RegistrationFakes.Now) };

        var result = await new ChangeDisplayNameHandler(new CurrentCaller(Caller), names,
            NameChecks.Create(), new RegistrationFakes.Clock()).HandleAsync("  Asha ", CancellationToken.None);

        var changed = Assert.IsType<ChangeDisplayNameResult.Changed>(result);
        Assert.Equal(RegistrationFakes.Now + NameChangeRules.DisplayNameCooldown, changed.NextChangeAt);
        Assert.Equal(("display", "Asha"), Assert.Single(names.Changes));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\u202E")]
    public async Task AnInvalidDisplayNameNeverReachesTheDatabaseAsync(string? name)
    {
        var names = new Names();

        var result = await new ChangeDisplayNameHandler(new CurrentCaller(Caller), names,
            NameChecks.Create(), new RegistrationFakes.Clock()).HandleAsync(name, CancellationToken.None);

        Assert.IsType<ChangeDisplayNameResult.Invalid>(result);
        Assert.Empty(names.Changes);
    }

    [Fact]
    public async Task ABadNameNeverReachesTheDatabaseAsync()
    {
        var names = new Names();

        Assert.IsType<ChangeDisplayNameResult.NotAllowed>(await new ChangeDisplayNameHandler(new CurrentCaller(Caller),
            names, NameChecks.Create(), new RegistrationFakes.Clock()).HandleAsync("A Turnip", CancellationToken.None));
        Assert.IsType<ChangeUsernameResult.NotAllowed>(await new ChangeUsernameHandler(new CurrentCaller(Caller),
            names, NameChecks.Create(), new RegistrationFakes.Clock())
            .HandleAsync("official.support", CancellationToken.None));

        Assert.Empty(names.Changes);
    }

    [Fact]
    public async Task DisplayNameOutcomesAreMappedAsync()
    {
        var next = RegistrationFakes.Now + TimeSpan.FromDays(3);
        var handler = (NameChange outcome, CallerIdentity identity) => new ChangeDisplayNameHandler(
            new CurrentCaller(identity), new Names { Outcome = outcome }, NameChecks.Create(),
            new RegistrationFakes.Clock())
            .HandleAsync("Asha", CancellationToken.None);

        Assert.Equal(next, Assert.IsType<ChangeDisplayNameResult.TooSoon>(
            await handler(new NameChange.TooSoon(next), Caller)).NextChangeAt);
        Assert.IsType<ChangeDisplayNameResult.NotAllowed>(await handler(new NameChange.NotAllowed(), Caller));
        Assert.IsType<ChangeDisplayNameResult.Forbidden>(await handler(new NameChange.Unavailable(), Caller));
        Assert.IsType<ChangeDisplayNameResult.Forbidden>(await handler(new NameChange.Unavailable(), Outsider));
        // Saving the same name again keeps the earlier wait, and none when the name never changed.
        Assert.Null(Assert.IsType<ChangeDisplayNameResult.Changed>(
            await handler(new NameChange.Saved("Asha", null), Caller)).NextChangeAt);
    }

    [Fact]
    public async Task AUsernameIsLowercasedBeforeSavingAsync()
    {
        var names = new Names { Outcome = new NameChange.Saved("new.name", RegistrationFakes.Now) };

        var result = await new ChangeUsernameHandler(new CurrentCaller(Caller), names, NameChecks.Create(),
            new RegistrationFakes.Clock())
            .HandleAsync("New.Name", CancellationToken.None);

        var changed = Assert.IsType<ChangeUsernameResult.Changed>(result);
        Assert.Equal(RegistrationFakes.Now + NameChangeRules.UsernameCooldown, changed.NextChangeAt);
        Assert.Equal(("username", "new.name"), Assert.Single(names.Changes));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ab")]
    [InlineData("support")]
    [InlineData("a..b")]
    public async Task AnInvalidUsernameNeverReachesTheDatabaseAsync(string? name)
    {
        var names = new Names();

        var result = await new ChangeUsernameHandler(new CurrentCaller(Caller), names, NameChecks.Create(),
            new RegistrationFakes.Clock())
            .HandleAsync(name, CancellationToken.None);

        Assert.IsType<ChangeUsernameResult.Invalid>(result);
        Assert.Empty(names.Changes);
    }

    [Fact]
    public async Task UsernameOutcomesAreMappedAsync()
    {
        var next = RegistrationFakes.Now + TimeSpan.FromDays(3);
        var handler = (NameChange outcome, CallerIdentity identity) => new ChangeUsernameHandler(
            new CurrentCaller(identity), new Names { Outcome = outcome }, NameChecks.Create(),
            new RegistrationFakes.Clock())
            .HandleAsync("asha", CancellationToken.None);

        Assert.Equal(next, Assert.IsType<ChangeUsernameResult.TooSoon>(
            await handler(new NameChange.TooSoon(next), Caller)).NextChangeAt);
        Assert.IsType<ChangeUsernameResult.NotAllowed>(await handler(new NameChange.NotAllowed(), Caller));
        Assert.IsType<ChangeUsernameResult.Unavailable>(await handler(new NameChange.Taken(), Caller));
        Assert.IsType<ChangeUsernameResult.Forbidden>(await handler(new NameChange.Unavailable(), Caller));
        Assert.IsType<ChangeUsernameResult.Forbidden>(await handler(new NameChange.Saved("asha", null), Outsider));
    }

    [Fact]
    public async Task AUsernameCheckFollowsTheRulesOfTheChangeAsync()
    {
        var names = new Names();
        var check = (string? name, CallerIdentity identity) => new CheckNewUsernameHandler(new CurrentCaller(identity),
            names, NameChecks.Create(), new RegistrationFakes.Clock()).HandleAsync(name, CancellationToken.None);

        Assert.IsType<CheckNewUsernameResult.Forbidden>(await check("asha", Outsider));
        Assert.IsType<CheckNewUsernameResult.Invalid>(await check("a..b", Caller));
        Assert.IsType<CheckNewUsernameResult.NotAllowed>(await check("official.support", Caller));
        Assert.Empty(names.Checks);

        Assert.Equal(new CheckNewUsernameResult.Checked("new.name", Available: true), await check("New.Name", Caller));
        Assert.Equal("new.name", Assert.Single(names.Checks));
        names.Check = UsernameCheck.Taken;
        Assert.Equal(new CheckNewUsernameResult.Checked("new.name", Available: false), await check("new.name", Caller));
        names.Check = UsernameCheck.NotAllowed;
        Assert.IsType<CheckNewUsernameResult.NotAllowed>(await check("new.name", Caller));
        names.Check = null;
        Assert.IsType<CheckNewUsernameResult.Forbidden>(await check("new.name", Caller));
    }
}
