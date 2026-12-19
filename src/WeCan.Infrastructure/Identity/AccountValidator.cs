using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace WeCan.Infrastructure.Identity;

internal sealed class AccountValidator(AccountStore store) : UserValidator<Account>
{
    public override async Task<IdentityResult> ValidateAsync(UserManager<Account> manager, Account user)
    {
        // Only an existing pre-Identity row can remain without a handle.
        if (user.UserName is null && await store.Users.AsNoTracking()
            .AnyAsync(existing => existing.Id == user.Id && existing.UserName == null))
        {
            return IdentityResult.Success;
        }

        return await base.ValidateAsync(manager, user);
    }
}
