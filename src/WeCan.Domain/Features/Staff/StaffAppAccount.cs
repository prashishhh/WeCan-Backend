namespace WeCan.Domain.Features.Staff;

/// <summary>
/// Whether a member of the team has a WeCan account of their own. Cases about it always go to somebody else.
/// </summary>
public enum StaffAppAccount
{
    /// <summary>Nobody has said yet, or the linked account is gone.</summary>
    Unknown = 0,

    /// <summary>The account is linked.</summary>
    Linked = 1,

    /// <summary>Whoever invited them said that they have none.</summary>
    None = 2
}
