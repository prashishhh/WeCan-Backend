namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>
/// How a verification code reaches a person. Values match <c>registration_idempotency.delivery_channel</c> in
/// migration 013.
/// </summary>
public enum DeliveryChannel : short
{
    /// <summary>An email to the address being verified.</summary>
    Email = 1,

    /// <summary>A WhatsApp message to the phone number being verified. There is no SMS fallback.</summary>
    WhatsApp = 2
}
