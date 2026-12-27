using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.People.PersonChoices;

/// <summary>Removes choices about cards that no longer count.</summary>
public sealed class PersonChoiceCleanup(IPersonChoices choices, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "people choices";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        choices.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
