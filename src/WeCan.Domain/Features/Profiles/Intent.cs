namespace WeCan.Domain.Features.Profiles;

/// <summary>What a person looks for in Discovery. Values match <c>user_intents.intent</c> and are never renumbered.</summary>
/// <remarks>Dating is left out at launch (decision C9), so it is not a value here and cannot be chosen or stored.</remarks>
public enum Intent
{
    /// <summary>New friends.</summary>
    Friendship = 1,

    /// <summary>Company for going out and meeting people.</summary>
    Socializing = 2,

    /// <summary>People to do things with.</summary>
    Activities = 3,

    /// <summary>Learning together.</summary>
    Study = 4,

    /// <summary>Exercising together. No fitness or health data is collected.</summary>
    Fitness = 5,

    /// <summary>Seeing new places.</summary>
    Exploration = 6,

    /// <summary>Professional contacts.</summary>
    ProfessionalNetworking = 7
}
