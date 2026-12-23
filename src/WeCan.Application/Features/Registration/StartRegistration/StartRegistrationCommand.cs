namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>Input for starting a registration, as received from the client and not yet validated.</summary>
/// <param name="Method">The requested sign-up method. Only <c>email</c> is accepted at present.</param>
/// <param name="Email">The email address for the <c>email</c> method.</param>
/// <param name="PhoneNumber">The phone number for the <c>phone</c> method.</param>
/// <param name="IdempotencyKey">Optional client key that makes a retried request replay the first result.</param>
public sealed record StartRegistrationCommand(string? Method, string? Email, string? PhoneNumber,
    string? IdempotencyKey = null);
