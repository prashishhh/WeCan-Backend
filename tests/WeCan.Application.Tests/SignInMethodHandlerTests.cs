using WeCan.Application.Features.Login.ListSignInMethods;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Login.UnlinkSignInMethod;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class SignInMethodHandlerTests
{
    private static readonly Guid Account = Guid.Parse("8091a2b3-c4d5-4e6f-8a7b-9c0d1e2f3a08");
    private static readonly Guid Session = Guid.Parse("91a2b3c4-d5e6-4f70-8b8c-9d0e1f2a3b09");

    private sealed class Caller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Events : ILoginEvents
    {
        public List<string> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add(eventType);
            return Task.CompletedTask;
        }
    }

    private static Caller Signed() => new(new CallerIdentity.Account(Account, Session));

    private static Caller External() => new(new CallerIdentity.External("https://identity.example.invalid", "alice"));

    private static UnlinkSignInMethodHandler Unlink(ICurrentCaller caller, SignInMethodFakes.Links links,
        SignInMethodFakes.Mail? mail = null, Events? events = null) =>
        new(caller, links, SignInMethodFakes.Notices(mail ?? new SignInMethodFakes.Mail(), events ?? new Events()),
            new RegistrationFakes.Clock());

    [Fact]
    public async Task ListReturnsApiNamesInAFixedOrderAsync()
    {
        var links = new SignInMethodFakes.Links(methods: new AccountSignInMethods(true,
            [ExternalProvider.Google, ExternalProvider.Apple]));

        var result = await new ListSignInMethodsHandler(Signed(), links).HandleAsync(CancellationToken.None);

        var found = Assert.IsType<ListSignInMethodsResult.Found>(result);
        Assert.True(found.HasPassword);
        Assert.Equal(["google", "apple"], found.Providers);
    }

    [Fact]
    public async Task ListRefusesAnExternalTokenAndAnInactiveAccountAsync()
    {
        var links = new SignInMethodFakes.Links(methods: new AccountSignInMethods(true, []));
        Assert.IsType<ListSignInMethodsResult.Forbidden>(
            await new ListSignInMethodsHandler(External(), links).HandleAsync(CancellationToken.None));
        Assert.IsType<ListSignInMethodsResult.Forbidden>(
            await new ListSignInMethodsHandler(Signed(), new SignInMethodFakes.Links()).HandleAsync(
                CancellationToken.None));
    }

    [Fact]
    public async Task UnlinkAsksForARecentSignInAndSendsANoticeAsync()
    {
        var links = new SignInMethodFakes.Links(unlink: new UnlinkOutcome.Unlinked("person@example.invalid"));
        var mail = new SignInMethodFakes.Mail();
        var events = new Events();

        var result = await Unlink(Signed(), links, mail, events).HandleAsync("apple", CancellationToken.None);

        Assert.IsType<UnlinkSignInMethodResult.Unlinked>(result);
        var call = Assert.Single(links.Unlinked);
        Assert.Equal((Account, Session, ExternalProvider.Apple), (call.User, call.Session, call.Provider));
        Assert.Equal(RegistrationFakes.Now - SignInMethodRules.RecentSignIn, call.Since);
        Assert.Equal([("person@example.invalid", "Apple", false)], mail.Sent);
        Assert.Equal([LoginEvents.SignInMethodNotified], events.Recorded);
    }

    [Theory]
    [InlineData("Google")]
    [InlineData("facebook")]
    [InlineData("")]
    [InlineData(null)]
    public async Task AnUnknownProviderNameNeverReachesTheStoreAsync(string? name)
    {
        var links = new SignInMethodFakes.Links(unlink: new UnlinkOutcome.Unlinked(null));

        var result = await Unlink(Signed(), links).HandleAsync(name, CancellationToken.None);

        Assert.IsType<UnlinkSignInMethodResult.NotLinked>(result);
        Assert.Empty(links.Unlinked);
    }

    [Fact]
    public async Task UnlinkMapsEveryRefusalAndSendsNoNoticeAsync()
    {
        var cases = new (UnlinkOutcome Outcome, Type Expected)[]
        {
            (new UnlinkOutcome.NotLinked(), typeof(UnlinkSignInMethodResult.NotLinked)),
            (new UnlinkOutcome.LastMethod(), typeof(UnlinkSignInMethodResult.LastMethod)),
            (new UnlinkOutcome.SignInTooOld(), typeof(UnlinkSignInMethodResult.RecentSignInRequired)),
            (new UnlinkOutcome.Unavailable(), typeof(UnlinkSignInMethodResult.Forbidden))
        };
        foreach (var (outcome, expected) in cases)
        {
            var mail = new SignInMethodFakes.Mail();
            var result = await Unlink(Signed(), new SignInMethodFakes.Links(unlink: outcome), mail)
                .HandleAsync("google", CancellationToken.None);
            Assert.IsType(expected, result);
            Assert.Empty(mail.Sent);
        }

        var external = new SignInMethodFakes.Links(unlink: new UnlinkOutcome.Unlinked(null));
        Assert.IsType<UnlinkSignInMethodResult.Forbidden>(
            await Unlink(External(), external).HandleAsync("google", CancellationToken.None));
        Assert.Empty(external.Unlinked);
    }

    [Fact]
    public async Task AnAccountWithoutAnAddressGetsNoNoticeAsync()
    {
        var mail = new SignInMethodFakes.Mail();
        var result = await Unlink(Signed(), new SignInMethodFakes.Links(unlink: new UnlinkOutcome.Unlinked(null)), mail)
            .HandleAsync("google", CancellationToken.None);

        Assert.IsType<UnlinkSignInMethodResult.Unlinked>(result);
        Assert.Empty(mail.Sent);
    }
}
