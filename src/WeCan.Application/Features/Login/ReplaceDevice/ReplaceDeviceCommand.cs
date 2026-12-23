using WeCan.Application.Features.Login.SignIn;

namespace WeCan.Application.Features.Login.ReplaceDevice;

/// <summary>The choice of a device to sign out, made on the sign-in page after reaching the device limit.</summary>
/// <param name="SelectionToken">The single-use token from the device-limit page.</param>
/// <param name="SessionToSignOut">The chosen session, as submitted. Checked against the account's live sessions.</param>
/// <param name="Device">The client, scopes and device kind of the new sign-in.</param>
public sealed record ReplaceDeviceCommand(string? SelectionToken, Guid? SessionToSignOut, SignInDevice Device);
