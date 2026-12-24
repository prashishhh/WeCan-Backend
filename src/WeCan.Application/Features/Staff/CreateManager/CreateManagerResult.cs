namespace WeCan.Application.Features.Staff.CreateManager;

/// <summary>The outcome of creating the first manager.</summary>
public abstract record CreateManagerResult
{
    private CreateManagerResult() { }

    /// <summary>The manager opens this link within 48 hours. It holds a secret.</summary>
    public sealed record Ready(Uri Link) : CreateManagerResult;

    /// <summary>The address or the name is not usable.</summary>
    public sealed record Invalid : CreateManagerResult;

    /// <summary>Another manager can sign in and invites people in the dashboard.</summary>
    public sealed record ManagerExists : CreateManagerResult;

    /// <summary>The address belongs to an open staff account that is not a manager.</summary>
    public sealed record AlreadyStaff : CreateManagerResult;
}
