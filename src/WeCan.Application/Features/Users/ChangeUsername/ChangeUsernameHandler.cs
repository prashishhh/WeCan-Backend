using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.AccountNames;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.ChangeUsername;

/// <summary>Changes the caller's username, at most once every 30 days.</summary>
/// <remarks>
/// <para>
/// The name follows the registration rules (3–30 letters, digits, underscores and periods, reserved names refused) and
/// is stored in lowercase, so a change of letter case alone is the same username: it succeeds without a change or a
/// cooldown.
/// </para>
/// <para>
/// The new name must be free of other accounts and of holds. The name given up is held for 30 days, so nobody can take
/// it over at once and impersonate the holder; the holder cannot take it back either, because their own cooldown lasts
/// as long.
/// </para>
/// <para>
/// When staff required a new name, the wait does not count, and a name that they refused before is not accepted again.
/// </para>
/// </remarks>
public sealed class ChangeUsernameHandler(ICurrentCaller caller, IAccountNames names, PublicNameCheck check,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ChangeUsernameResult> HandleAsync(string? username, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ChangeUsernameResult.Forbidden();
        }

        if (Username.TryCreate(username) is not { } name)
        {
            return new ChangeUsernameResult.Invalid();
        }

        if (!await check.AllowsAsync(name, cancellationToken))
        {
            return new ChangeUsernameResult.NotAllowed();
        }

        var now = clock.GetUtcNow();
        return await names.ChangeUsernameAsync(account.UserId, name.Value, now, cancellationToken) switch
        {
            NameChange.Saved saved => new ChangeUsernameResult.Changed(saved.Value,
                NameChangeRules.NextUsernameChange(saved.ChangedAt, now)),
            NameChange.TooSoon wait => new ChangeUsernameResult.TooSoon(wait.NextChangeAt),
            NameChange.Taken => new ChangeUsernameResult.Unavailable(),
            NameChange.NotAllowed => new ChangeUsernameResult.NotAllowed(),
            NameChange.Unavailable => new ChangeUsernameResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected username outcome.")
        };
    }
}
