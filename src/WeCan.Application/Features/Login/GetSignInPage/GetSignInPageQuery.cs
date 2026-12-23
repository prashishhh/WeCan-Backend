namespace WeCan.Application.Features.Login.GetSignInPage;

/// <summary>A request for the sign-in form.</summary>
/// <param name="LoginHint">
/// The optional <c>login_hint</c> the app sent, such as the address or number just registered. Untrusted: used only to fill in
/// the form.
/// </param>
public sealed record GetSignInPageQuery(string? LoginHint);
