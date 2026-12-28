using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Bands.ChangeBandPermission;
using WeCan.Application.Features.Bands.ConnectBand;
using WeCan.Application.Features.Bands.DeleteBandData;
using WeCan.Application.Features.Bands.DisconnectBand;
using WeCan.Application.Features.Bands.GetBand;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class BandOperationTests
{
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly Guid PersonId = Guid.NewGuid();
    private static readonly Caller Person = new(new CallerIdentity.Account(PersonId, Guid.NewGuid()));
    private static readonly Caller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class Caller(CallerIdentity identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Store : IBands
    {
        public List<string> Calls { get; } = [];

        public Task<BandState?> ReadAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<BandState?>(null);

        public Task<Refusal?> GiveAsync(Guid userId, BandConsent permission, Guid documentId, DateTimeOffset now,
            CancellationToken cancellationToken) => NoteAsync(userId, $"give {permission}");

        public Task WithdrawAsync(Guid userId, BandConsent permission, DateTimeOffset now,
            CancellationToken cancellationToken) => NoteAsync(userId, $"withdraw {permission}");

        public Task<Refusal?> ConnectAsync(Guid userId, ConnectingBand band, DateTimeOffset now,
            CancellationToken cancellationToken) => NoteAsync(userId, $"connect {band.Model}");

        public Task DisconnectAsync(Guid userId, CancellationToken cancellationToken) =>
            NoteAsync(userId, "disconnect");

        public Task DeleteAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
            NoteAsync(userId, "delete");

        private Task<Refusal?> NoteAsync(Guid userId, string call)
        {
            Assert.Equal(PersonId, userId);
            Calls.Add(call);
            return Task.FromResult<Refusal?>(null);
        }
    }

    [Fact]
    public async Task OnlyAWeCanAccountHasABandAsync()
    {
        var store = new Store();
        var read = await new GetBandHandler(Outsider, store).HandleAsync(CancellationToken.None);
        Assert.IsType<Refusal.Forbidden>(Assert.IsType<Outcome<BandState>.Refused>(read).Reason);
        Assert.IsType<Refusal.Forbidden>(await new ChangeBandPermissionHandler(Outsider, store, Clock)
            .HandleAsync(new ChangeBandPermissionCommand("health_data", false, null), CancellationToken.None));
        Assert.IsType<Refusal.Forbidden>(await new ConnectBandHandler(Outsider, store, Clock)
            .HandleAsync(new ConnectBandCommand(Guid.NewGuid(), "hk50", null), CancellationToken.None));
        Assert.IsType<Refusal.Forbidden>(
            await new DisconnectBandHandler(Outsider, store).HandleAsync(CancellationToken.None));
        Assert.IsType<Refusal.Forbidden>(
            await new DeleteBandDataHandler(Outsider, store, Clock).HandleAsync(CancellationToken.None));
        Assert.Empty(store.Calls);

        var ineligible = await new GetBandHandler(Person, store).HandleAsync(CancellationToken.None);
        Assert.IsType<Refusal.NotEligible>(Assert.IsType<Outcome<BandState>.Refused>(ineligible).Reason);
    }

    [Fact]
    public async Task EachRequestReachesTheCallersOwnBandAsync()
    {
        var store = new Store();
        var permission = new ChangeBandPermissionHandler(Person, store, Clock);
        Assert.Null(await permission.HandleAsync(new ChangeBandPermissionCommand("health_data", true, Guid.NewGuid()),
            CancellationToken.None));
        Assert.Null(await permission.HandleAsync(new ChangeBandPermissionCommand("band_collection", false, null),
            CancellationToken.None));
        Assert.Null(await new ConnectBandHandler(Person, store, Clock)
            .HandleAsync(new ConnectBandCommand(Guid.NewGuid(), "hk50", null), CancellationToken.None));
        Assert.Null(await new DisconnectBandHandler(Person, store).HandleAsync(CancellationToken.None));
        Assert.Null(await new DeleteBandDataHandler(Person, store, Clock).HandleAsync(CancellationToken.None));
        Assert.Equal(["give HealthData", "withdraw Collection", "connect hk50", "disconnect", "delete"], store.Calls);
    }
}
