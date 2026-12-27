namespace WeCan.Domain.Features.Discovery;

/// <summary>The features of Discovery that a switch opens. Values match <c>feature_switches.feature</c> and are never renumbered.</summary>
public enum DiscoveryFeature
{
    /// <summary>Finding people.</summary>
    People = 1,

    /// <summary>WE CAN NOW: being free right now.</summary>
    Now = 2,

    /// <summary>Small plans with a group chat.</summary>
    Activities = 3,

    /// <summary>Groups with members and posts.</summary>
    Communities = 4,

    /// <summary>Plans that people register for.</summary>
    Events = 5,

    /// <summary>Places to go.</summary>
    Places = 6,

    /// <summary>Jobs, volunteering and projects.</summary>
    Opportunities = 7,

    /// <summary>The cards of People. It works only while <see cref="People"/> is open too.</summary>
    Swiping = 8
}
