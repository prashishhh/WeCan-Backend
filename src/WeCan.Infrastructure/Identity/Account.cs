using Microsoft.AspNetCore.Identity;
using WeCan.Domain.Features.Users;

namespace WeCan.Infrastructure.Identity;

internal sealed class Account : IdentityUser<Guid>
{
    private Account() { }

    public AccountStatus Status { get; private set; }

    // The database checks the complete registration at transaction commit.
    public static Account ForRegistration(string username) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = username,
        Status = AccountStatus.Active
    };

    /// <summary>
    /// An account known only by its identifier, for checking a stored password hash. Identity's hasher takes the
    /// account but does not read it.
    /// </summary>
    public static Account ForPasswordCheck(Guid id) => new() { Id = id };
}
