namespace WeCan.Api.Features.Staff.ConfirmStaffIdentity;

/// <summary>The renewed confirmation.</summary>
/// <param name="ConfirmedUntil">Until when sensitive actions work without another code.</param>
public sealed record ConfirmStaffIdentityResponse(DateTimeOffset ConfirmedUntil);
