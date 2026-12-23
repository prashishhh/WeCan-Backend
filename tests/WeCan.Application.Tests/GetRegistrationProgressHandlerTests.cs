using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.GetRegistrationProgress;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class GetRegistrationProgressHandlerTests
{
    private sealed class Caller(RegistrationAccess? access) : ICurrentRegistration
    {
        public RegistrationAccess? GetAccess() => access;
    }

    private sealed class Reader(RegistrationProgress? draft) : IRegistrationProgressReader
    {
        public RegistrationAccess? Received { get; private set; }
        public CancellationToken Token { get; private set; }

        public Task<RegistrationProgress?> ReadAsync(RegistrationAccess access, CancellationToken cancellationToken)
        {
            Received = access;
            Token = cancellationToken;
            return Task.FromResult(draft);
        }
    }

    [Fact]
    public async Task MissingOrCancelledRequestsNeverReadPrivateFieldsAsync()
    {
        var reader = new Reader(null);
        var missing = new GetRegistrationProgressHandler(new Caller(null), reader);
        Assert.Null(await missing.HandleAsync(CancellationToken.None));
        var caller = new Caller(new RegistrationAccess(Guid.NewGuid(), Guid.NewGuid()));
        var handler = new GetRegistrationProgressHandler(caller, reader);
        await Assert.ThrowsAsync<OperationCanceledException>(() => handler.HandleAsync(new CancellationToken(true)));
        Assert.Null(reader.Received);
    }

    [Fact]
    public async Task ReaderRechecksBothIdentifiersAndCanDenyStaleAccessAsync()
    {
        using var source = new CancellationTokenSource();
        var access = new RegistrationAccess(Guid.NewGuid(), Guid.NewGuid());
        var reader = new Reader(null);
        var handler = new GetRegistrationProgressHandler(new Caller(access), reader);
        Assert.Null(await handler.HandleAsync(source.Token));
        Assert.Equal(access, reader.Received);
        Assert.Equal(source.Token, reader.Token);
    }

    [Theory]
    [InlineData(null, null, false, null, false, "personalDetails")]
    [InlineData("Private", null, true, "handle", true, "personalDetails")]
    [InlineData("Private", "Public", false, "handle", true, "personalDetails")]
    [InlineData("Private", "Public", true, null, true, "username")]
    [InlineData("Private", "Public", true, "handle", false, "consents")]
    [InlineData("Private", "Public", true, "handle", true, "complete")]
    public async Task FirstUnfinishedStepComesFromStorageAsync(string? name, string? display, bool birthday,
        string? username, bool consents, string expected)
    {
        var draft = new RegistrationProgress(RegistrationFakes.Now.AddHours(1), name, display,
            birthday ? new DateOnly(1990, 1, 1) : null, username, [], consents);
        var caller = new Caller(new RegistrationAccess(Guid.NewGuid(), Guid.NewGuid()));
        var result = await new GetRegistrationProgressHandler(caller, new Reader(draft))
            .HandleAsync(CancellationToken.None);
        Assert.NotNull(result);
        Assert.Equal(expected, result.NextStep);
        Assert.Equal(nameof(RegistrationProgress), result.ToString());
    }

    [Theory]
    [InlineData("terms", "accept")]
    [InlineData("privacy", "acknowledge")]
    [InlineData("marketing", null)]
    public void OptionalOptInIsDistinctFromMandatoryActions(string type, string? expected)
    {
        var document = new RegistrationDocument(Guid.NewGuid(), type, "1", new Uri("https://example.invalid/policy"));
        Assert.Equal(expected, document.RequiredAction);
    }
}
