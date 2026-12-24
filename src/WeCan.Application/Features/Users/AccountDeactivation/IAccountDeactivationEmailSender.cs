namespace WeCan.Application.Features.Users.AccountDeactivation;

/// <summary>Sends the notices that tell an account's holder it was deactivated or reactivated.</summary>
public interface IAccountDeactivationEmailSender
{
    /// <summary>Sends one notice. Returns whether the email provider accepted it; a failure is never retried.</summary>
    /// <param name="email">The account's confirmed address.</param>
    /// <param name="notice">What happened.</param>
    /// <param name="changedAt">When it happened.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendDeactivationNoticeAsync(string email, DeactivationNotice notice, DateTimeOffset changedAt,
        CancellationToken cancellationToken);
}

/// <summary>The deactivation notices.</summary>
public enum DeactivationNotice
{
    /// <summary>The holder deactivated the account; it explains how to reactivate it.</summary>
    Deactivated = 1,

    /// <summary>The holder signed in and reactivated the account.</summary>
    Reactivated = 2
}
