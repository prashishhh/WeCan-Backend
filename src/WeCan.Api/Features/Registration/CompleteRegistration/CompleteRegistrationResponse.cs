namespace WeCan.Api.Features.Registration.CompleteRegistration;

/// <summary>Confirms the account exists. No session or token is issued: the person signs in next.</summary>
public sealed record CompleteRegistrationResponse(string Status, string NextStep);
