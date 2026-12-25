using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.FeatureSwitches;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.SetFeatureSwitch;

/// <summary>Opens or closes one feature for everybody.</summary>
/// <remarks>
/// It reaches every person at once, so it needs a manager, a recent code, a reason, and the name of the feature typed a
/// second time. A click on the wrong row therefore changes nothing.
/// </remarks>
public sealed class SetFeatureSwitchHandler(ICurrentStaff caller, IFeatureSwitchDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="featureCode">The feature.</param>
    /// <param name="isOn">Whether people can use it from now on.</param>
    /// <param name="confirm">The code of the feature again.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the change before it is saved.</param>
    public async Task<SetFeatureSwitchResult> HandleAsync(string? featureCode, bool isOn, string? confirm,
        string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new SetFeatureSwitchResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        if (!StaffRules.IsConfirmed(access.ConfirmedAt, now))
        {
            return new SetFeatureSwitchResult.ConfirmationRequired();
        }

        if (DiscoveryFeatureCodes.Parse(featureCode) is not { } feature)
        {
            return new SetFeatureSwitchResult.NotFound();
        }

        if (!string.Equals(confirm, featureCode, StringComparison.Ordinal))
        {
            return new SetFeatureSwitchResult.Invalid("confirm");
        }

        if (StaffDecision.TryCreate(access, reason, now) is not { } decision)
        {
            return new SetFeatureSwitchResult.Invalid("reason");
        }

        return await desk.SetAsync(feature, isOn, decision, cancellationToken) is { } changed
            ? new SetFeatureSwitchResult.Changed(changed)
            : new SetFeatureSwitchResult.AlreadySet();
    }
}
