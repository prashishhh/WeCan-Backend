using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Registration.SaveRegistrationConsents;
using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class RegistrationCompletionHandlerTests
{
    private static readonly RegistrationAccess Access = new(Guid.NewGuid(), Guid.NewGuid());

    private sealed class Caller(RegistrationAccess? access) : ICurrentRegistration
    {
        public RegistrationAccess? GetAccess() => access;
    }

    private sealed class Consents : IRegistrationConsents
    {
        public IReadOnlyList<ConsentDecision>? Received { get; private set; }

        public Task<ConsentsOutcome> SaveAsync(RegistrationAccess access, IReadOnlyList<ConsentDecision> decisions,
            CancellationToken cancellationToken)
        {
            Received = decisions;
            return Task.FromResult<ConsentsOutcome>(new ConsentsOutcome.Saved([]));
        }
    }

    private sealed class Completions(CompletionOutcome outcome) : IRegistrationCompletions
    {
        public int Calls { get; private set; }

        public List<string?> Passwords { get; } = [];

        public Task<CompletionOutcome> CompleteAsync(RegistrationAccess access, string? password,
            CancellationToken cancellationToken)
        {
            Calls++;
            Passwords.Add(password);
            return Task.FromResult(outcome);
        }
    }

    private sealed class Welcome : IWelcomeEmailSender
    {
        public List<(string Email, string Username, bool Cancellable)> Sent { get; } = [];

        public Task<bool> SendWelcomeAsync(string email, string username, CancellationToken cancellationToken)
        {
            Sent.Add((email, username, cancellationToken.CanBeCanceled));
            return Task.FromResult(false);
        }
    }

    private static SaveRegistrationConsentsCommand Command(params (Guid Id, string? Version, string? Action)[] inputs) =>
        new([.. inputs.Select(input => new ConsentDecisionInput(input.Id, input.Version, input.Action))]);

    [Fact]
    public async Task ValidDecisionsReachTheStoreParsedAsync()
    {
        var store = new Consents();
        var terms = Guid.NewGuid();
        var privacy = Guid.NewGuid();
        var result = await new SaveRegistrationConsentsHandler(new Caller(Access), store).HandleAsync(
            Command((terms, "1", "accept"), (privacy, "1", "acknowledge")), CancellationToken.None);
        Assert.IsType<ConsentsOutcome.Saved>(result);
        Assert.Equal([new ConsentDecision(terms, "1", ConsentAction.Accept),
            new ConsentDecision(privacy, "1", ConsentAction.Acknowledge)], store.Received);
    }

    public static TheoryData<SaveRegistrationConsentsCommand> MalformedCommands()
    {
        var id = Guid.NewGuid();
        return new TheoryData<SaveRegistrationConsentsCommand>
        {
            new SaveRegistrationConsentsCommand(null),
            Command(),
            Command((Guid.Empty, "1", "accept")),
            Command((id, null, "accept")),
            Command((id, " ", "accept")),
            Command((id, "1", null)),
            Command((id, "1", "withdraw")),
            Command((id, "1", "accept"), (id, "1", "accept")),
            Command((Guid.NewGuid(), "1", "accept"), (Guid.NewGuid(), "1", "accept"), (Guid.NewGuid(), "1", "accept"),
                (Guid.NewGuid(), "1", "accept")),
            new SaveRegistrationConsentsCommand([null!])
        };
    }

    [Theory]
    [MemberData(nameof(MalformedCommands))]
    public async Task MalformedDecisionsNeverReachTheStoreAsync(SaveRegistrationConsentsCommand command)
    {
        var store = new Consents();
        var result = await new SaveRegistrationConsentsHandler(new Caller(Access), store)
            .HandleAsync(command, CancellationToken.None);
        Assert.IsType<ConsentsOutcome.Invalid>(result);
        Assert.Null(store.Received);
    }

    [Fact]
    public async Task MissingCredentialIsRefusedBeforeAnyWorkAsync()
    {
        var store = new Consents();
        Assert.IsType<ConsentsOutcome.VerificationRequired>(await new SaveRegistrationConsentsHandler(
            new Caller(null), store).HandleAsync(Command((Guid.NewGuid(), "1", "accept")), CancellationToken.None));
        Assert.Null(store.Received);

        var completions = new Completions(new CompletionOutcome.Completed(Guid.NewGuid(), "a@example.invalid", "a"));
        var welcome = new Welcome();
        Assert.IsType<CompletionOutcome.VerificationRequired>(await new CompleteRegistrationHandler(
            new Caller(null), completions, welcome).HandleAsync("correct horse battery staple", CancellationToken.None));
        Assert.Equal(0, completions.Calls);
        Assert.Empty(welcome.Sent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task AMissingPasswordIsJudgedByTheStoredDraftAsync(string? password)
    {
        // Only the draft knows whether the sign-up needs a password, so the handler passes the value on unchanged.
        var refused = new CompletionOutcome.PasswordRejected(PasswordProblem.TooShort);
        var completions = new Completions(refused);
        var result = await new CompleteRegistrationHandler(new Caller(Access), completions, new Welcome())
            .HandleAsync(password, CancellationToken.None);
        Assert.Equal(refused, result);
        Assert.Equal([password], completions.Passwords);
    }

    [Fact]
    public async Task PhoneAccountIsCreatedWithoutAWelcomeMessageAsync()
    {
        var created = new CompletionOutcome.Completed(Guid.NewGuid(), null, "person");
        var welcome = new Welcome();
        var result = await new CompleteRegistrationHandler(new Caller(Access), new Completions(created), welcome)
            .HandleAsync("correct horse battery staple", CancellationToken.None);
        Assert.Equal(created, result);
        Assert.Empty(welcome.Sent);
    }

    [Fact]
    public async Task WelcomeFollowsOnlyACreatedAccountAndIgnoresRequestCancellationAsync()
    {
        using var request = new CancellationTokenSource();
        var created = new CompletionOutcome.Completed(Guid.NewGuid(), "person@example.invalid", "person");
        var welcome = new Welcome();
        var result = await new CompleteRegistrationHandler(new Caller(Access), new Completions(created), welcome)
            .HandleAsync("correct horse battery staple", request.Token);

        // A failed welcome email never changes the result: the account already exists.
        Assert.Equal(created, result);
        Assert.Equal([("person@example.invalid", "person", false)], welcome.Sent);

        foreach (var refused in new CompletionOutcome[]
        {
            new CompletionOutcome.StepRequired(), new CompletionOutcome.ConsentOutdated(),
            new CompletionOutcome.UsernameUnavailable(), new CompletionOutcome.IdentityConflict(),
            new CompletionOutcome.PasswordRejected(PasswordProblem.Blocked)
        })
        {
            var silent = new Welcome();
            Assert.Equal(refused, await new CompleteRegistrationHandler(new Caller(Access), new Completions(refused),
                silent).HandleAsync("correct horse battery staple", CancellationToken.None));
            Assert.Empty(silent.Sent);
        }
    }
}
