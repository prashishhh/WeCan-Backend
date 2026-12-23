namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>Input for starting a registration, as received from the client and not yet validated.</summary>
/// <param name="Method">The requested sign-up method: <c>email</c> or <c>phone</c>.</param>
/// <param name="Email">The email address for the <c>email</c> method. Must be absent for <c>phone</c>.</param>
/// <param name="PhoneNumber">
/// The international phone number for the <c>phone</c> method. Must be absent for <c>email</c>.
/// </param>
/// <param name="IdempotencyKey">Optional client key that makes a retried request replay the first result.</param>
public sealed record StartRegistrationCommand(string? Method, string? Email, string? PhoneNumber,
    string? IdempotencyKey = null);
