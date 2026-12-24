using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>Where a sign-up code goes: a validated email address or a validated phone number.</summary>
public abstract record CodeDestination
{
    private CodeDestination() { }

    /// <summary>The sign-up method that uses this destination.</summary>
    public abstract RegistrationMethod Method { get; }

    /// <summary>How the code is delivered.</summary>
    public abstract DeliveryChannel Channel { get; }

    /// <summary>The value stored in the draft and used for delivery.</summary>
    public abstract string Address { get; }

    /// <summary>The value shared by every spelling of the destination. Used for limits and lookups.</summary>
    public abstract string LookupKey { get; }

    /// <summary>The partly hidden form shown to the person.</summary>
    public abstract string Masked { get; }

    /// <summary>An email address, verified by an emailed code.</summary>
    public sealed record ToEmail(EmailDestination Value) : CodeDestination
    {
        public override RegistrationMethod Method => RegistrationMethod.Email;
        public override DeliveryChannel Channel => DeliveryChannel.Email;
        public override string Address => Value.Address;
        public override string LookupKey => Value.LookupKey;
        public override string Masked => Value.Masked;
    }

    /// <summary>A mobile number, verified by a code sent over WhatsApp.</summary>
    public sealed record ToPhone(PhoneDestination Value) : CodeDestination
    {
        public override RegistrationMethod Method => RegistrationMethod.Phone;
        public override DeliveryChannel Channel => DeliveryChannel.WhatsApp;
        public override string Address => Value.Number;
        public override string LookupKey => Value.LookupKey;
        public override string Masked => Value.Masked;
    }
}
