namespace WeCan.Domain.Features.Staff;

/// <summary>What a member of the team may do in the dashboard. A manager may do everything that staff may.</summary>
public enum StaffRole : short
{
    /// <summary>Checks photos and listings, handles reports, hides content, warns, suspends and lifts a suspension.</summary>
    Staff = 1,

    /// <summary>Also bans, handles cases about staff themselves, and invites and closes staff accounts.</summary>
    Manager = 2
}
