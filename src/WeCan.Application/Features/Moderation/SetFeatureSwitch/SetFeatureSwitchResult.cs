using WeCan.Application.Features.Moderation.FeatureSwitches;

namespace WeCan.Application.Features.Moderation.SetFeatureSwitch;

/// <summary>The outcome of opening or closing a feature. Contains no HTTP types.</summary>
public abstract record SetFeatureSwitchResult
{
    private SetFeatureSwitchResult() { }

    /// <summary>The switch has its new position.</summary>
    public sealed record Changed(FeatureSwitch Switch) : SetFeatureSwitchResult;

    /// <summary>A field is missing or not usable, or the confirmation names another feature.</summary>
    public sealed record Invalid(string Field) : SetFeatureSwitchResult;

    /// <summary>There is no such feature.</summary>
    public sealed record NotFound : SetFeatureSwitchResult;

    /// <summary>It is in that position already, perhaps since another manager changed it.</summary>
    public sealed record AlreadySet : SetFeatureSwitchResult;

    /// <summary>The last code from the authenticator app is too old for this.</summary>
    public sealed record ConfirmationRequired : SetFeatureSwitchResult;

    /// <summary>The caller is not a manager.</summary>
    public sealed record Forbidden : SetFeatureSwitchResult;
}
