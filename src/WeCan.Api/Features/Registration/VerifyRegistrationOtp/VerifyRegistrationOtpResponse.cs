using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.VerifyRegistrationOtp;

/// <summary>
/// Response for a correct code. The token fields appear only for a new or resumed draft, never for an existing
/// account.
/// </summary>
/// <param name="Status"><c>verified</c>, <c>registrationPending</c> or <c>accountExists</c>.</param>
/// <param name="NextStep"><c>personalDetails</c>, <c>resumeRegistration</c> or <c>signIn</c>.</param>
/// <param name="RegistrationToken">Bearer token for the remaining registration steps only.</param>
/// <param name="TokenExpiresAt">When the token stops working, in UTC.</param>
/// <param name="DraftExpiresAt">When the draft expires, in UTC. Never extended.</param>
public sealed record VerifyRegistrationOtpResponse(
    string Status,
    string NextStep,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RegistrationToken = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? TokenExpiresAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? DraftExpiresAt = null);
