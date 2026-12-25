namespace WeCan.Application.Features.Staff.Invitations;

/// <summary>Where the staff dashboard lives.</summary>
/// <param name="Address">The root address of the website, from <c>Staff:DashboardUrl</c>.</param>
public sealed record StaffDashboard(Uri Address)
{
    /// <summary>
    /// The link of an invitation. The secret follows a #, a part that browsers never send to a server, so it stays out
    /// of every access log.
    /// </summary>
    public Uri InvitationLink(string token) => new(Address, $"invitation#{token}");
}
