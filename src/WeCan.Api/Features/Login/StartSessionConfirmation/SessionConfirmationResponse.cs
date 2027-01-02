namespace WeCan.Api.Features.Login.StartSessionConfirmation;

/// <summary>A started confirmation of who is using the calling session.</summary>
/// <param name="Confirmation">The value of the sign-in page's <c>session_confirmation</c>. Works once.</param>
/// <param name="ExpiresAt">When it stops working, in UTC.</param>
public sealed record SessionConfirmationResponse(string Confirmation, DateTimeOffset ExpiresAt)
{
    /// <summary>Keeps the value out of any log line that formats the response.</summary>
    public override string ToString() => nameof(SessionConfirmationResponse);
}
