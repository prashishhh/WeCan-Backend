namespace WeCan.Domain.Features.Users;

public enum AccountStatus : short
{
    Active = 1,
    Suspended = 2,
    Deactivated = 3,
    PendingDeletion = 4,
    Deleted = 5,
    Banned = 6
}
