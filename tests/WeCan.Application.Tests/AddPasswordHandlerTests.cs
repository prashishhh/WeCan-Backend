using WeCan.Application.Features.Login.AddPassword;
using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class AddPasswordHandlerTests
{
    private static readonly Guid Account = Guid.Parse("f7a8b9c0-d1e2-4f3a-8b4c-5d6e7f8a9b15");
    private static readonly Guid Session = Guid.Parse("a8b9c0d1-e2f3-4a4b-8c5d-6e7f8a9b0c16");

    private sealed class Caller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Additions : IPasswordAdditions
    {
        public PasswordAdditionOutcome Outcome { get; set; } = new PasswordAdditionOutcome.Added("person@example.com");

        public List<(Guid User, Guid Session, DateTimeOffset Since, string Password)> Calls { get; } = [];

        public Task<PasswordAdditionOutcome> AddAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
            string password, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add((userId, sessionId, signedInSince, password));
            return Task.FromResult(Outcome);
        }
    }

    private sealed class Emails(bool accepts = true) : IPasswordResetEmailSender
    {
        public List<string> Added { get; } = [];

        public Task<bool> SendPasswordResetCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Not used here.");

        public Task<bool> SendPasswordChangedAsync(string email, DateTimeOffset changedAt,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Not used here.");

        public Task<bool> SendPasswordAddedAsync(string email, DateTimeOffset addedAt,
            CancellationToken cancellationToken)
        {
            Added.Add(email);
            return Task.FromResult(accepts);
        }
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

    private static AddPasswordHandler Handler(Additions additions, Emails emails, Events events,
        CallerIdentity? identity = null) =>
        new(new Caller(identity ?? new CallerIdentity.Account(Account, Session)), additions, emails, events,
            new RegistrationFakes.Clock());

    [Fact]
    public async Task AddingAPasswordNeedsARecentSignInAndSendsANoticeAsync()
    {
        var additions = new Additions();
        var emails = new Emails();
        var events = new Events();

        var result = await Handler(additions, emails, events)
            .HandleAsync("correct horse battery staple", CancellationToken.None);

        Assert.IsType<AddPasswordResult.Added>(result);
        Assert.Equal((Account, Session, RegistrationFakes.Now - SignInMethodRules.RecentSignIn,
            "correct horse battery staple"), Assert.Single(additions.Calls));
        Assert.Equal("person@example.com", Assert.Single(emails.Added));
        Assert.Equal(LoginEvents.PasswordAddedNotified, Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task AFailedOrMissingNoticeIsNotRecordedAsync()
    {
        var events = new Events();
        await Handler(new Additions(), new Emails(accepts: false), events)
            .HandleAsync("correct horse battery staple", CancellationToken.None);
        var emails = new Emails();
        await Handler(new Additions { Outcome = new PasswordAdditionOutcome.Added(null) }, emails, events)
            .HandleAsync("correct horse battery staple", CancellationToken.None);

        Assert.Empty(events.Recorded);
        Assert.Empty(emails.Added);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task NoPasswordIsTooShortAndNeverReachesTheDatabaseAsync(string? password)
    {
        var additions = new Additions();

        var result = await Handler(additions, new Emails(), new Events())
            .HandleAsync(password, CancellationToken.None);

        Assert.Equal(PasswordProblem.TooShort, Assert.IsType<AddPasswordResult.Rejected>(result).Problem);
        Assert.Empty(additions.Calls);
    }

    [Fact]
    public async Task EveryRefusalIsMappedAndSendsNothingAsync()
    {
        var emails = new Emails();
        async Task<AddPasswordResult> Run(PasswordAdditionOutcome outcome) =>
            await Handler(new Additions { Outcome = outcome }, emails, new Events())
                .HandleAsync("correct horse battery staple", CancellationToken.None);

        Assert.IsType<AddPasswordResult.RecentSignInRequired>(await Run(new PasswordAdditionOutcome.SignInTooOld()));
        Assert.IsType<AddPasswordResult.AlreadySet>(await Run(new PasswordAdditionOutcome.AlreadySet()));
        Assert.IsType<AddPasswordResult.NoSignInContact>(await Run(new PasswordAdditionOutcome.NoSignInContact()));
        Assert.Equal(PasswordProblem.Blocked, Assert.IsType<AddPasswordResult.Rejected>(
            await Run(new PasswordAdditionOutcome.Rejected(PasswordProblem.Blocked))).Problem);
        Assert.IsType<AddPasswordResult.Forbidden>(await Run(new PasswordAdditionOutcome.Unavailable()));
        Assert.Empty(emails.Added);
    }

    [Fact]
    public async Task AnOutsideTokenIsForbiddenAsync()
    {
        var additions = new Additions();

        var result = await Handler(additions, new Emails(), new Events(),
            new CallerIdentity.External("https://id.example.invalid", "alice"))
            .HandleAsync("correct horse battery staple", CancellationToken.None);

        Assert.IsType<AddPasswordResult.Forbidden>(result);
        Assert.Empty(additions.Calls);
    }
}
