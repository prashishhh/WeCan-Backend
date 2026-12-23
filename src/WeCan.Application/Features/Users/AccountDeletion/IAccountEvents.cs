namespace WeCan.Application.Features.Users.AccountDeletion;

/// <summary>Records an account security event outside a store's own transaction.</summary>
public interface IAccountEvents
{
    /// <summary>Records one event.</summary>
    /// <param name="eventType">One of the types in <c>AccountEvents</c>.</param>
    /// <param name="userId">The account.</param>
    /// <param name="occurredAt">When it happened.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task RecordAsync(string eventType, Guid userId, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}
