namespace WeCan.Api.Features.Users.RequestAccountDeletion;

/// <summary>The answer to a deletion request.</summary>
/// <param name="DeletesAt">
/// When the account and its personal data are deleted, unless the holder signs in and chooses to keep it before then.
/// </param>
/// <param name="AppleAccess">
/// What happened to WeCan's access to a linked Apple ID: <c>revoked</c>, <c>not_revoked</c> (the app shows how to
/// stop using Sign in with Apple for WeCan in the Apple ID settings), or null when no Apple ID is linked.
/// </param>
public sealed record AccountDeletionResponse(DateTimeOffset DeletesAt, string? AppleAccess);
