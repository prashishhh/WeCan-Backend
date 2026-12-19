using System.Text;
using Microsoft.AspNetCore.Identity;

namespace WeCan.Infrastructure.Identity;

internal sealed class PasswordLengthValidator : IPasswordValidator<Account>
{
    public Task<IdentityResult> ValidateAsync(UserManager<Account> manager, Account user, string? password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var length = 0;
        for (var index = 0; index < password.Length && length <= 128; length++)
        {
            if (!Rune.TryGetRuneAt(password, index, out var rune))
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "InvalidPasswordEncoding" }));
            }

            index += rune.Utf16SequenceLength;
        }

        return Task.FromResult(length switch
        {
            < 15 => IdentityResult.Failed(manager.ErrorDescriber.PasswordTooShort(15)),
            > 128 => IdentityResult.Failed(new IdentityError { Code = "PasswordTooLong", Description = "Maximum length is 128." }),
            _ => IdentityResult.Success
        });
    }
}
