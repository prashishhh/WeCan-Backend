using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class GetCurrentUserHandlerTests
{
    private static readonly Guid AccountId = Guid.Parse("3b4c5d6e-7f80-4a91-8b2c-3d4e5f6a7b03");

    private sealed class Caller(bool authenticated, bool wecan = false) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => !authenticated ? null
            : wecan ? new CallerIdentity.Account(AccountId, Guid.Parse("4c5d6e7f-8091-4ab2-8c3d-4e5f6a7b8c04")) : new CallerIdentity.External("issuer", "subject");
    }

    private sealed class Reader(User? user) : IUserReader
    {
        public int Calls { get; private set; }
        public int ById { get; private set; }
        public CancellationToken Received { get; private set; }

        public Task<User?> FindAsync(string issuer, string subject, CancellationToken cancellationToken)
        {
            Assert.Equal("issuer", issuer);
            Assert.Equal("subject", subject);
            Calls++;
            Received = cancellationToken;
            return Task.FromResult(user);
        }

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
        {
            Assert.Equal(AccountId, userId);
            ById++;
            Received = cancellationToken;
            return Task.FromResult(user);
        }
    }

    [Fact]
    public async Task OnlyVerifiedCallerIsQueriedAsync()
    {
        using var source = new CancellationTokenSource();
        var user = new User(Guid.NewGuid(), "Alice", AccountStatus.Active);
        var reader = new Reader(user);
        var result = await new GetCurrentUserHandler(new Caller(true), reader).HandleAsync(source.Token);
        Assert.Equal(new GetCurrentUserResult.Found(user.Id, user.DisplayName), result);
        Assert.Equal(1, reader.Calls);
        Assert.Equal(source.Token, reader.Received);
    }

    [Fact]
    public async Task MissingIdentityOrCancellationStopsLookupAsync()
    {
        var reader = new Reader(null);
        var handler = new GetCurrentUserHandler(new Caller(false), reader);
        Assert.IsType<GetCurrentUserResult.Forbidden>(await handler.HandleAsync(CancellationToken.None));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new GetCurrentUserHandler(new Caller(true), reader).HandleAsync(new CancellationToken(true)));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task MissingAndSuspendedUsersAreDistinctAsync()
    {
        var caller = new Caller(true);
        var missing = new GetCurrentUserHandler(caller, new Reader(null));
        var suspended = new GetCurrentUserHandler(caller, new Reader(new User(Guid.NewGuid(), "Alice", AccountStatus.Suspended)));
        Assert.IsType<GetCurrentUserResult.NotFound>(await missing.HandleAsync(CancellationToken.None));
        Assert.IsType<GetCurrentUserResult.Forbidden>(await suspended.HandleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WeCanTokensAreResolvedByAccountIdWithTheSameRulesAsync()
    {
        var caller = new Caller(true, wecan: true);
        var user = new User(AccountId, "Alice", AccountStatus.Active);
        var reader = new Reader(user);

        Assert.Equal(new GetCurrentUserResult.Found(user.Id, user.DisplayName),
            await new GetCurrentUserHandler(caller, reader).HandleAsync(CancellationToken.None));
        Assert.Equal((0, 1), (reader.Calls, reader.ById));
        Assert.IsType<GetCurrentUserResult.NotFound>(
            await new GetCurrentUserHandler(caller, new Reader(null)).HandleAsync(CancellationToken.None));
        Assert.IsType<GetCurrentUserResult.Forbidden>(await new GetCurrentUserHandler(caller,
            new Reader(new User(AccountId, "Alice", AccountStatus.Suspended))).HandleAsync(CancellationToken.None));
    }
}
