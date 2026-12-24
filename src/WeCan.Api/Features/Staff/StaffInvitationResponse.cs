namespace WeCan.Api.Features.Staff;

/// <summary>An account that waits for its invitation to be used.</summary>
/// <param name="Member">The account.</param>
/// <param name="EmailSent">
/// Whether the email provider accepted the invitation. When false, reset the sign-in to send another.
/// </param>
public sealed record StaffInvitationResponse(StaffMemberResponse Member, bool EmailSent);
