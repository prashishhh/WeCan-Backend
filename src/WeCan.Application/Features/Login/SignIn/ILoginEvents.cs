namespace WeCan.Application.Features.Login.SignIn;

/// <summary>Records sign-in security events. Stores only the type, the time and an optional account.</summary>
public interface ILoginEvents
{
    /// <summary>Records one event.</summary>
    /// <param name="eventType">One of the types in <c>LoginEvents</c>.</param>
    /// <param name="userId">The account the attempt identified, or null when none was identified.</param>
    /// <param name="occurredAt">When the attempt happened.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}
