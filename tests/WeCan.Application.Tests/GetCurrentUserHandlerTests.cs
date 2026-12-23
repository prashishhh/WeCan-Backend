using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class GetCurrentUserHandlerTests
{
    private sealed class Caller(bool authenticated) : ICurrentCaller
    {
        public (string Issuer, string Subject)? GetIdentity() => authenticated ? ("issuer", "subject") : null;
    }

    private sealed class Reader(User? user) : IUserReader
    {
        public int Calls { get; private set; }
        public CancellationToken Received { get; private set; }

        public Task<User?> FindAsync(string issuer, string subject, CancellationToken cancellationToken)
        {
            Assert.Equal("issuer", issuer);
            Assert.Equal("subject", subject);
            Calls++;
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
}
