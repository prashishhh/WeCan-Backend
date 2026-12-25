namespace WeCan.Domain.Features.Discovery;

/// <summary>
/// What a person can save for later. Values match <c>saved_items.item_type</c> and are never renumbered. People are not
/// among them: a list of saved people would let someone follow a person who never agreed to a contact.
/// </summary>
public enum SavedItemType
{
    /// <summary>An activity.</summary>
    Activity = 1,

    /// <summary>A community.</summary>
    Community = 2,

    /// <summary>An event.</summary>
    Event = 3,

    /// <summary>A place.</summary>
    Place = 4,

    /// <summary>An opportunity.</summary>
    Opportunity = 5
}
