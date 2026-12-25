namespace WeCan.Domain.Features.Discovery;

/// <summary>What a person takes part in, as My Discovery lists it.</summary>
public enum OwnItemType
{
    /// <summary>Activities they host, joined, asked to join or are invited to.</summary>
    Activity,

    /// <summary>Events they organize or registered for.</summary>
    Event,

    /// <summary>Communities they belong to, asked to join or are invited to.</summary>
    Community,

    /// <summary>Listings they published.</summary>
    Opportunity,

    /// <summary>What they applied for.</summary>
    Application
}
