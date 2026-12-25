namespace WeCan.Application.Features.Plans;

/// <summary>What became of a change (decision C47).</summary>
/// <param name="State">The stable code of the state of the record.</param>
/// <param name="ChangeWaits">
/// Whether a part of it waits for staff. Others keep seeing the approved version until they decide.
/// </param>
public sealed record ChangedContent(string State, bool ChangeWaits);
