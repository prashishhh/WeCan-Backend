using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.People.VisiblePeople;

namespace WeCan.Application.Features.People.GetPerson;

/// <summary>
/// Adds the request that a person sent to the caller to that person's profile. Every way to open a profile uses it. The
/// words of a request are read by the part that owns requests, so the part that reads people never reaches them.
/// </summary>
internal static class ReceivedRequestReading
{
    /// <summary>Builds the answer for a profile that was found.</summary>
    public static async Task<GetPersonResult> WithRequestAsync(this IConnections connections, Guid userId,
        PersonProfile person, DateTimeOffset now, CancellationToken cancellationToken) =>
        new GetPersonResult.Found(person, person.Card.Contact is { State: PersonContact.RequestReceived, Id: { } requestId }
            ? await connections.FindReceivedAsync(userId, requestId, now, cancellationToken)
            : null);
}
