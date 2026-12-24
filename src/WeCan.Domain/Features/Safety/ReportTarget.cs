namespace WeCan.Domain.Features.Safety;

/// <summary>
/// The kinds of things that can be reported. Values match <c>reports.target_type</c> and are never renumbered. Each
/// feature adds its own kind when it is built.
/// </summary>
public enum ReportTarget
{
    /// <summary>A person's Discovery profile, named by the account.</summary>
    Profile = 1,

    /// <summary>A connection request, by the person who received it.</summary>
    ConnectionRequest = 2
}
