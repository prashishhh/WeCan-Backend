using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.Applications;

/// <summary>Applications from one person to the listing of another.</summary>
/// <remarks>
/// Only the publisher reads them, and an applicant never learns of others. Every change locks the two people and then the
/// listing, as a block does, so an application, an answer and a block never overlap. The notification of a change, and the
/// chat that an accepted application opens, are saved in the same transaction.
/// </remarks>
public interface IOpportunityApplications
{
    /// <summary>
    /// Applies to a listing. A person has one application for each listing, so repeating it changes nothing and answers
    /// the first one.
    /// </summary>
    Task<Outcome<OwnApplication>> ApplyAsync(Guid userId, Guid opportunityId, string introduction, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Accepts an application to the caller's listing and opens the private chat of the two people, also after the listing
    /// closed. Returns the chat. Repeating it gives the same answer.
    /// </summary>
    Task<Outcome<Guid>> AcceptAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Declines an application to the caller's listing. Repeating it changes nothing.</summary>
    Task<Refusal?> DeclineAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Takes back the caller's own application. Repeating it changes nothing.</summary>
    Task<Refusal?> WithdrawAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>The applications to the caller's listing in one state, the newest first.</summary>
    Task<Outcome<Page<OpportunityApplication>>> ListAsync(Guid userId, Guid opportunityId, ApplicationState state,
        PageRequest page, CancellationToken cancellationToken);
}
