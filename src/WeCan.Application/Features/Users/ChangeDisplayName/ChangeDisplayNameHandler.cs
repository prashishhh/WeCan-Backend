using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.AccountNames;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.ChangeDisplayName;

/// <summary>Changes the caller's public display name, at most once every 14 days.</summary>
/// <remarks>
/// The name follows the registration rules: 1–50 visible characters in any script, emoji included, and duplicates
/// allowed. Only the display name changes; the private full name is never overwritten. Saving the current name again
/// succeeds without starting a cooldown.
/// When staff required a new name, the wait does not count, and a name that they refused before is not accepted again.
/// </remarks>
public sealed class ChangeDisplayNameHandler(ICurrentCaller caller, IAccountNames names, PublicNameCheck check,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ChangeDisplayNameResult> HandleAsync(string? displayName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ChangeDisplayNameResult.Forbidden();
        }

        if (PersonalDetails.NormalizeDisplayName(displayName) is not { } name)
        {
            return new ChangeDisplayNameResult.Invalid();
        }

        if (!await check.AllowsAsync(name, cancellationToken))
        {
            return new ChangeDisplayNameResult.NotAllowed();
        }

        var now = clock.GetUtcNow();
        return await names.ChangeDisplayNameAsync(account.UserId, name, now, cancellationToken) switch
        {
            NameChange.Saved saved => new ChangeDisplayNameResult.Changed(saved.Value,
                NameChangeRules.NextDisplayNameChange(saved.ChangedAt, now)),
            NameChange.TooSoon wait => new ChangeDisplayNameResult.TooSoon(wait.NextChangeAt),
            NameChange.NotAllowed => new ChangeDisplayNameResult.NotAllowed(),
            NameChange.Unavailable => new ChangeDisplayNameResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected display name outcome.")
        };
    }
}
