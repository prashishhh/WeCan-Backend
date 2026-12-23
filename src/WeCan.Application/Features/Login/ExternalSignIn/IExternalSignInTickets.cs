namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>
/// Stores a provider's answer between its callback and the authorization request that asked for it. Only a keyed
/// verifier of each ticket is stored, and a ticket works once, for its own request.
/// </summary>
public interface IExternalSignInTickets
{
    /// <summary>Stores a new ticket.</summary>
    Task CreateAsync(NewExternalTicket ticket, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a live ticket issued for this authorization request and returns its identity, or returns null for an
    /// unknown, used, expired or foreign ticket. Either way the ticket can no longer be used.
    /// </summary>
    Task<ExternalIdentity?> ConsumeAsync(byte[] ticketVerifier, byte[] requestBinding, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>A ticket to store.</summary>
/// <param name="Id">The ticket row identifier.</param>
/// <param name="TicketVerifier">The keyed verifier stored in place of the ticket.</param>
/// <param name="RequestBinding">A digest of the authorization request the ticket belongs to.</param>
/// <param name="Identity">The person the provider confirmed.</param>
/// <param name="CreatedAt">When the provider's answer was accepted.</param>
/// <param name="ExpiresAt">When the ticket stops working.</param>
public sealed record NewExternalTicket(Guid Id, byte[] TicketVerifier, byte[] RequestBinding, ExternalIdentity Identity,
    DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
