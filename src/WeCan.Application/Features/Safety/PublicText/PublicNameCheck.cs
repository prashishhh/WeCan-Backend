using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Safety.PublicText;

/// <summary>
/// Checks a username or display name before it is saved, at registration and at each change (decision C40): no banned
/// word, and nothing that looks like WeCan's own team.
/// </summary>
public sealed class PublicNameCheck(IPublicTextFilter filter)
{
    /// <summary>Whether a display name may be used. A failure to read the banned words refuses the save.</summary>
    public async Task<bool> AllowsAsync(string displayName, CancellationToken cancellationToken)
    {
        if (PublicNames.IsProtected(displayName))
        {
            return false;
        }

        foreach (var reading in PublicNames.Readings(displayName))
        {
            if (!await filter.AllowsAsync(reading, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a username may be used.</summary>
    public Task<bool> AllowsAsync(Username username, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(username);
        return AllowsAsync(username.Value, cancellationToken);
    }
}
