namespace WeCan.Domain.Features.People;

/// <summary>What a person decides about the card of another. Nobody else ever learns of it.</summary>
public enum PersonChoice
{
    /// <summary>The card goes away for some time.</summary>
    NotNow,

    /// <summary>The person would like to connect. It becomes a connection once the other one wants it too.</summary>
    Connect
}
