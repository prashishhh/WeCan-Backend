using WeCan.Application.Features.Opportunities.Applications;

namespace WeCan.Api.Features.Opportunities;

/// <summary>The caller's own application to a listing.</summary>
/// <param name="ApplicationId">Its identifier.</param>
/// <param name="Status">pending, accepted, declined or withdrawn.</param>
/// <param name="ConversationId">The chat with the publisher once it is accepted, otherwise null.</param>
/// <param name="Introduction">What the caller wrote. Null after staff removed it.</param>
/// <param name="AppliedAt">When the caller last sent it, in UTC.</param>
public sealed record OwnApplicationResponse(Guid ApplicationId, string Status, Guid? ConversationId,
    string? Introduction, DateTimeOffset AppliedAt)
{
    /// <summary>Maps the application's record to the contract.</summary>
    internal static OwnApplicationResponse From(OwnApplication own) =>
        new(own.Id, own.StateCode, own.ConversationId, own.Introduction, own.AppliedAt);
}
