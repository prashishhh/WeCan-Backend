namespace WeCan.Api.Features.People.ChoosePerson;

/// <summary>What the caller decided about a card.</summary>
/// <param name="Choice"><c>connect</c> or <c>not_now</c>.</param>
public sealed record ChoosePersonRequest(string? Choice);
