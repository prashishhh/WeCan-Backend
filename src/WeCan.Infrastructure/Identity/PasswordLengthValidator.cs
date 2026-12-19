using Microsoft.AspNetCore.Identity;

namespace WeCan.Infrastructure.Identity;

internal sealed class PasswordLengthValidator : IPasswordValidator<Account>
{
    public Task<IdentityResult> ValidateAsync(UserManager<Account> manager, Account user, string? password)
        => Task.FromResult(password is { Length: > 128 }
            ? IdentityResult.Failed(new IdentityError { Code = "PasswordTooLong", Description = "Maximum length is 128." })
            : IdentityResult.Success);
}
