using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Moderation.ListStaffPlaces;

/// <summary>Finds places for the team, also those that people do not see.</summary>
public sealed class ListStaffPlacesHandler(ICurrentStaff caller, IPlaceDesk desk)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="command">The filter and the page, as the dashboard sent them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListStaffPlacesResult> HandleAsync(ListStaffPlacesCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(command);
        if (caller.GetAccess() is null)
        {
            return new ListStaffPlacesResult.Forbidden();
        }

        return StaffPlaceFilter.TryCreate(command.Name, command.State, command.AreaCode) is { } filter
            && PageRequest.TryCreate(command.Cursor, command.Limit) is { } page
                ? new ListStaffPlacesResult.Found(await desk.ListAsync(filter, page, cancellationToken))
                : new ListStaffPlacesResult.Invalid();
    }
}
