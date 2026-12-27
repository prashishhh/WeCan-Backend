using WeCan.Application.Paging;
using WeCan.Domain.Features.People;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.People.VisiblePeople;

/// <summary>The people who chose to appear, as one caller may see them.</summary>
/// <remarks>
/// Whoever is hidden, suspended, or blocked either way is left out before anything is ordered or counted, so no page is
/// shorter because of them.
/// </remarks>
public interface IVisiblePeople
{
    /// <summary>The people who fit the filter, the best fitting first.</summary>
    Task<PeopleReading> BrowseAsync(Guid userId, PeopleFilter filter, RankedRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// The same people without those the caller already decided about, asked or is connected with. Whoever declined a
    /// request of theirs, or ended a connection lately, does not meet them again at once.
    /// </summary>
    Task<PeopleReading> BrowseUndecidedAsync(Guid userId, PeopleFilter filter, RankedRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Opens the profile of one person and checks everything again.</summary>
    Task<PersonReading> OpenAsync(Guid userId, Guid otherId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Opens the profile of the person with this exact username, with the same checks and the same answers.</summary>
    Task<PersonReading> OpenAsync(Guid userId, Username username, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>The outcome of browsing people, in the database.</summary>
public abstract record PeopleReading
{
    private PeopleReading() { }

    /// <summary>One page of the list.</summary>
    public sealed record Found(RankedPage<PersonCard> Page) : PeopleReading;

    /// <summary>The caller has not finished their own setup. A photo that waits for staff is no obstacle.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : PeopleReading;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : PeopleReading;
}

/// <summary>The outcome of opening a profile, in the database.</summary>
public abstract record PersonReading
{
    private PersonReading() { }

    /// <summary>The profile.</summary>
    public sealed record Found(PersonProfile Person) : PersonReading;

    /// <summary>
    /// The person does not exist, is the caller, is hidden or not active, or is blocked either way. The reason is never
    /// told apart.
    /// </summary>
    public sealed record NotFound : PersonReading;

    /// <summary>The caller has not finished their own setup. A photo that waits for staff is no obstacle.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : PersonReading;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : PersonReading;
}
