namespace WeCan.Api.Features.Login.CompletePasswordReset;

/// <summary>Confirms the new password. No session or token is issued: the person signs in next.</summary>
/// <param name="Status">Always <c>passwordChanged</c>.</param>
/// <param name="NextStep">Always <c>signIn</c>.</param>
public sealed record CompletePasswordResetResponse(string Status, string NextStep);
