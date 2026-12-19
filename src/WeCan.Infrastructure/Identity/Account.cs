using Microsoft.AspNetCore.Identity;

namespace WeCan.Infrastructure.Identity;

internal sealed class Account : IdentityUser<Guid>
{
    public Account() => Id = Guid.CreateVersion7();

    public AccountStatus Status { get; set; } = AccountStatus.Active;
}

internal enum AccountStatus : short
{
    Active = 1,
    Suspended = 2,
    Deactivated = 3,
    PendingDeletion = 4,
    Deleted = 5,
    Banned = 6
}
