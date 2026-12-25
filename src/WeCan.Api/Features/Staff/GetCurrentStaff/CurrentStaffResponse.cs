namespace WeCan.Api.Features.Staff.GetCurrentStaff;

/// <summary>Who is signed in to the dashboard.</summary>
/// <param name="Member">The account.</param>
/// <param name="ConfirmedUntil">Until when sensitive actions work without a new authenticator code.</param>
public sealed record CurrentStaffResponse(StaffMemberResponse Member, DateTimeOffset ConfirmedUntil);
