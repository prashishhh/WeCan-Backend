namespace WeCan.Domain.Features.Users;

public sealed class User
{
    public User(Guid id, string displayName, bool isSuspended)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A user must have an ID.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        Id = id;
        DisplayName = displayName;
        IsSuspended = isSuspended;
    }

    public Guid Id { get; }
    public string DisplayName { get; }
    public bool IsSuspended { get; }
    public bool CanReadProfile => !IsSuspended;
}
