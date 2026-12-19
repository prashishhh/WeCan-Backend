namespace WeCan.Domain.Features.Users;

public sealed class User
{
    public User(Guid id, string displayName, AccountStatus status, bool legacySuspended = false)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A user must have an ID.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        Id = id;
        DisplayName = displayName;
        Status = status;
        LegacySuspended = legacySuspended;
    }

    public Guid Id { get; }
    public string DisplayName { get; }
    public AccountStatus Status { get; }
    private bool LegacySuspended { get; }
    public bool CanReadProfile => Status == AccountStatus.Active && !LegacySuspended;
}
