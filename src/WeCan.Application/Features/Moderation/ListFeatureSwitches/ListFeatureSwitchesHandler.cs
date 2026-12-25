using WeCan.Application.Features.Moderation.FeatureSwitches;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.ListFeatureSwitches;

/// <summary>Shows a manager which features are open, and who changed them last.</summary>
public sealed class ListFeatureSwitchesHandler(ICurrentStaff caller, IFeatureSwitchDesk desk)
{
    /// <summary>Runs the operation. Returns null when the caller is not a manager.</summary>
    public async Task<IReadOnlyList<FeatureSwitch>?> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { IsManager: true } ? await desk.ListAsync(cancellationToken) : null;
    }
}
