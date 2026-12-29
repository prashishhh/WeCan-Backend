using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.AccountNames;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Users.CheckNewUsername;

/// <summary>
/// Tells the caller whether a username is free before they change to it, by the rules of the change and without revealing
/// who has it or why it is not free. Nothing is reserved.
/// </summary>
/// <remarks>The wait between two changes is not part of the answer. Reading the names says when it ends.</remarks>
public sealed class CheckNewUsernameHandler(ICurrentCaller caller, IAccountNames names, PublicNameCheck check,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<CheckNewUsernameResult> HandleAsync(string? username, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new CheckNewUsernameResult.Forbidden();
        }

        if (Username.TryCreate(username) is not { } name)
        {
            return new CheckNewUsernameResult.Invalid();
        }

        if (!await check.AllowsAsync(name, cancellationToken))
        {
            return new CheckNewUsernameResult.NotAllowed();
        }

        return await names.CheckUsernameAsync(account.UserId, name.Value, clock.GetUtcNow(), cancellationToken) switch
        {
            UsernameCheck.Free => new CheckNewUsernameResult.Checked(name.Value, Available: true),
            UsernameCheck.Taken => new CheckNewUsernameResult.Checked(name.Value, Available: false),
            UsernameCheck.NotAllowed => new CheckNewUsernameResult.NotAllowed(),
            null => new CheckNewUsernameResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected username check outcome.")
        };
    }
}
