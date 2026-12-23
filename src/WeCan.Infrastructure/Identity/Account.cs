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
}
