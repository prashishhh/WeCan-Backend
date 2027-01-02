namespace WeCan.Api.Features.Login.CompleteSessionConfirmation;

/// <summary>A confirmed session.</summary>
/// <param name="ConfirmedUntil">Until when changes that need a recent sign-in are possible, in UTC.</param>
public sealed record ConfirmedSessionResponse(DateTimeOffset ConfirmedUntil);
