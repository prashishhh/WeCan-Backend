using WeCan.Application.Features.Moderation.Accounts;

namespace WeCan.Api.Features.Moderation.FindAccount;

/// <summary>The outcome of a search.</summary>
/// <param name="Account">The account, or null when nothing matches.</param>
public sealed record FindAccountResponse(FoundAccountResponse? Account);

/// <summary>An account that was found.</summary>
/// <param name="Person">The person.</param>
/// <param name="CanHandle">False when only somebody else on the team may open the account and decide about it.</param>
public sealed record FoundAccountResponse(ReviewedPersonResponse Person, bool CanHandle)
{
    /// <summary>Maps the application's account to the contract.</summary>
    internal static FoundAccountResponse? From(FoundAccount? account) => account is null
        ? null : new FoundAccountResponse(ReviewedPersonResponse.From(account.Person), account.CanHandle);
}
