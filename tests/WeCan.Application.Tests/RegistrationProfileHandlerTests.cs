using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.AuthenticateRegistration;
using WeCan.Application.Features.Registration.CheckUsernameAvailability;
using WeCan.Application.Features.Registration.SavePersonalDetails;
using WeCan.Application.Features.Registration.SaveUsername;
using WeCan.Application.Features.Registration.SuggestUsernames;
using WeCan.Domain.Features.Registration;
using Xunit;
using static WeCan.Application.Tests.RegistrationFakes;

namespace WeCan.Application.Tests;

public sealed class RegistrationProfileHandlerTests
{
    private static readonly RegistrationAccess Owner = new(Guid.NewGuid(), Guid.NewGuid());
    private static readonly DateOnly Birthday = new(2009, 1, 1);

    private sealed class Caller(RegistrationAccess? access) : ICurrentRegistration
    {
        public RegistrationAccess? GetAccess() => access;
    }

    private sealed class Tokens : IRegistrationTokens
    {
        public byte[]? Received { get; private set; }

        public Task<RegistrationAccess?> FindAsync(byte[] verifier, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Assert.Equal(Now, now);
            Received = verifier;
            return Task.FromResult<RegistrationAccess?>(Owner);
        }
    }

    private sealed class Profiles : IRegistrationProfiles
    {
        public PersonalDetails? Saved { get; private set; }
        public bool Ended { get; private set; }
        public CancellationToken Received { get; private set; }
        public int Calls { get; private set; }
        public int AvailableCount { get; set; } = 10;

        private void Record(RegistrationAccess access, CancellationToken token)
        {
            Assert.Equal(Owner, access);
            Received = token;
            Calls++;
        }

        public Task<ProfileResult> SaveDetailsAsync(RegistrationAccess access, PersonalDetails details,
            CancellationToken cancellationToken)
        {
            Record(access, cancellationToken);
            Saved = details;
            return Task.FromResult<ProfileResult>(new ProfileResult.DetailsSaved(false));
        }

        public Task<ProfileResult> EndIneligibleAttemptAsync(RegistrationAccess access,
            CancellationToken cancellationToken)
        {
            Record(access, cancellationToken);
            Ended = true;
            return Task.FromResult<ProfileResult>(new ProfileResult.AgeIneligible());
        }

        public Task<DraftName?> ReadNameAsync(RegistrationAccess access, CancellationToken cancellationToken)
        {
            Record(access, cancellationToken);
            return Task.FromResult<DraftName?>(new DraftName("Test Applicant"));
        }

        public Task<UsernameOptions?> AvailableAsync(RegistrationAccess access, IReadOnlyList<Username> candidates,
            CancellationToken cancellationToken)
        {
            Record(access, cancellationToken);
            return Task.FromResult<UsernameOptions?>(new UsernameOptions(true,
                candidates.Take(AvailableCount).Select(candidate => candidate.Value).ToArray()));
        }

        public Task<ProfileResult> SaveUsernameAsync(RegistrationAccess access, Username username,
            CancellationToken cancellationToken)
        {
            Record(access, cancellationToken);
            return Task.FromResult<ProfileResult>(new ProfileResult.UsernameSaved(username.Value));
        }
    }

    [Fact]
    public async Task OnlyAWellFormedCredentialReachesTheLookupAsAVerifierAsync()
    {
        var tokens = new Tokens();
        var hasher = new Hasher();
        var handler = new AuthenticateRegistrationHandler(tokens, hasher, new Clock());
        Assert.Null(await handler.HandleAsync(null, CancellationToken.None));
        Assert.Null(await handler.HandleAsync(new string('a', 42) + ".", CancellationToken.None));
        Assert.Null(await handler.HandleAsync(new string('a', 44), CancellationToken.None));
        Assert.Null(tokens.Received);
        var token = RegistrationToken.Generate();
        Assert.Equal(Owner, await handler.HandleAsync(token, CancellationToken.None));
        Assert.Equal(hasher.TokenVerifier(token), tokens.Received);
    }

    [Fact]
    public async Task MissingAccessPreventsEveryReadAndWriteAsync()
    {
        var profiles = new Profiles();
        var caller = new Caller(null);
        var token = CancellationToken.None;
        Assert.IsType<ProfileResult.VerificationRequired>(await new SavePersonalDetailsHandler(caller, profiles,
            NameChecks.Create(), new Clock()).HandleAsync("Name", "Public", Birthday, token));
        Assert.IsType<ProfileResult.VerificationRequired>(
            await new CheckUsernameAvailabilityHandler(caller, profiles, NameChecks.Create()).HandleAsync("alice", token));
        Assert.IsType<ProfileResult.VerificationRequired>(
            await new SuggestUsernamesHandler(caller, profiles, NameChecks.Create()).HandleAsync(token));
        Assert.IsType<ProfileResult.VerificationRequired>(
            await new SaveUsernameHandler(caller, profiles, NameChecks.Create()).HandleAsync("alice", token));
        Assert.Equal(0, profiles.Calls);
    }

    [Fact]
    public async Task BirthdayUsesTheUtcDayAndOnlyEligibleDetailsAreStoredAsync()
    {
        var profiles = new Profiles();
        var clock = new Clock { Current = Now.AddHours(-12).AddTicks(-1) };
        var handler = new SavePersonalDetailsHandler(new Caller(Owner), profiles, NameChecks.Create(), clock);
        var rejected = await handler.HandleAsync("Private", "Public", Birthday, CancellationToken.None);
        Assert.IsType<ProfileResult.AgeIneligible>(rejected);
        Assert.True(profiles.Ended);
        Assert.Null(profiles.Saved);

        var fresh = new Profiles();
        clock.Current = clock.Current.AddTicks(1);
        var accepted = await new SavePersonalDetailsHandler(new Caller(Owner), fresh, NameChecks.Create(), clock)
            .HandleAsync(" Private ", " Public ", Birthday, CancellationToken.None);
        Assert.Equal(new ProfileResult.DetailsSaved(false), accepted);
        Assert.Equal("Private", fresh.Saved?.FullName);
        Assert.Equal("Public", fresh.Saved?.DisplayName);
        Assert.Equal(Birthday, fresh.Saved?.DateOfBirth);
    }

    [Theory]
    [InlineData(10, 5)]
    [InlineData(3, 3)]
    [InlineData(0, 0)]
    public async Task SuggestionsUseTheSavedNameAndOnlyAvailableCandidatesAsync(int available, int expected)
    {
        using var source = new CancellationTokenSource();
        var profiles = new Profiles { AvailableCount = available };
        var result = await new SuggestUsernamesHandler(new Caller(Owner), profiles,
            NameChecks.Create()).HandleAsync(source.Token);
        var names = Assert.IsType<ProfileResult.Suggestions>(result).Usernames;
        Assert.Equal(expected, names.Count);
        if (expected > 0)
        {
            Assert.Equal("testapplicant", names[0]);
        }

        Assert.Equal(source.Token, profiles.Received);
    }

    [Fact]
    public async Task LookupAndSaveAgreeOnCanonicalNamesAndCancellationAsync()
    {
        using var source = new CancellationTokenSource();
        var profiles = new Profiles();
        var caller = new Caller(Owner);
        var check = new CheckUsernameAvailabilityHandler(caller, profiles, NameChecks.Create());
        var save = new SaveUsernameHandler(caller, profiles, NameChecks.Create());
        Assert.IsType<ProfileResult.Invalid>(await check.HandleAsync("Admin", source.Token));
        Assert.IsType<ProfileResult.Invalid>(await save.HandleAsync("Admin", source.Token));
        Assert.Equal(0, profiles.Calls);
        Assert.Equal(new ProfileResult.Availability("alice", true), await check.HandleAsync(" Alice ", source.Token));
        Assert.Equal(new ProfileResult.UsernameSaved("alice"), await save.HandleAsync("ALICE", source.Token));
        Assert.Equal(source.Token, profiles.Received);
        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => save.HandleAsync("bob", source.Token));
        Assert.Equal(2, profiles.Calls);
    }

    [Theory]
    [InlineData("turnip_99")]
    [InlineData("wecan.nepal")]
    [InlineData("the_admin")]
    public async Task ABadNameNeverReachesTheDraftAsync(string name)
    {
        var profiles = new Profiles();
        var caller = new Caller(Owner);

        Assert.IsType<ProfileResult.NameNotAllowed>(await new SaveUsernameHandler(caller, profiles, NameChecks.Create())
            .HandleAsync(name, CancellationToken.None));
        Assert.IsType<ProfileResult.NameNotAllowed>(await new CheckUsernameAvailabilityHandler(caller, profiles,
            NameChecks.Create()).HandleAsync(name, CancellationToken.None));
        Assert.IsType<ProfileResult.NameNotAllowed>(await new SavePersonalDetailsHandler(caller, profiles,
            NameChecks.Create(), new Clock()).HandleAsync("Private", name, Birthday, CancellationToken.None));

        Assert.Equal(0, profiles.Calls);
        Assert.Null(profiles.Saved);
    }
}
