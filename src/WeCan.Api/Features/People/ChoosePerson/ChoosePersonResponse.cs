namespace WeCan.Api.Features.People.ChoosePerson;

/// <summary>What became of a choice.</summary>
/// <param name="State">
/// <c>saved</c>, which says nothing about the other person, or <c>connected</c> when both want to connect.
/// </param>
/// <param name="ConnectionId">The new connection, or null.</param>
/// <param name="ConversationId">The chat of the two people, or null.</param>
public sealed record ChoosePersonResponse(string State, Guid? ConnectionId, Guid? ConversationId);
