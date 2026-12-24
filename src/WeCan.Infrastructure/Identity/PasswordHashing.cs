using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Infrastructure.Identity;

/// <summary>
/// Checks a new password with every Identity password validator, as account creation does, and hashes it with
/// Identity's hasher. Shared by a password reset and by adding a password to a Google or Apple account.
/// </summary>
internal static class PasswordHashing
{
    /// <summary>Returns the problem that refuses the password, or its hash.</summary>
    /// <param name="scopes">Creates the scope that resolves Identity's user manager.</param>
    /// <param name="userId">The account the password is for.</param>
    /// <param name="password">The new password, never logged.</param>
    public static async Task<(PasswordProblem? Problem, string? Hash)> HashAsync(IServiceScopeFactory scopes,
        Guid userId, string password)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var account = Account.ForPasswordCheck(userId);
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, account, password);
            codes.UnionWith(result.Errors.Select(error => error.Code));
        }

        if (codes.Count == 0)
        {
            return (null, users.PasswordHasher.HashPassword(account, password));
        }

        return (PasswordProblems.From(codes)
            ?? throw new InvalidOperationException("Identity refused a password for an unpublished reason."), null);
    }
}
