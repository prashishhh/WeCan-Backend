using WeCan.Application.Features.Staff.CreateManager;

namespace WeCan.Api.Features.Staff.CreateManager;

/// <summary>
/// The server command <c>create-manager --email … --name …</c>, which creates the first manager or gives the only
/// manager a new invitation. It uses the configuration of the API and never starts the web server.
/// </summary>
internal static class CreateManagerCommand
{
    /// <summary>The first argument that selects the command.</summary>
    public const string Name = "create-manager";

    /// <summary>Runs the command and returns the exit code: 0 when a link was made.</summary>
    /// <param name="services">The services of the API.</param>
    /// <param name="email">The value of <c>--email</c>.</param>
    /// <param name="name">The value of <c>--name</c>.</param>
    /// <param name="output">Where the link is written, once, for the person at the server.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    public static async Task<int> RunAsync(IServiceProvider services, string? email, string? name, TextWriter output,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<CreateManagerHandler>() is not { } handler)
        {
            await output.WriteLineAsync("Staff accounts need TokenServer:Enabled.");
            return 1;
        }

        var (code, message) = await handler.HandleAsync(email, name, cancellationToken) switch
        {
            CreateManagerResult.Ready ready => (0,
                $"Open this link within 48 hours to set up the manager account. Share it with nobody.\n{ready.Link.AbsoluteUri}"),
            CreateManagerResult.Invalid => (1,
                "Usage: create-manager --email <address> --name \"<name>\". The address or the name is not usable."),
            CreateManagerResult.ManagerExists => (1,
                "Another manager can already sign in. Ask that manager for an invitation in the dashboard."),
            CreateManagerResult.AlreadyStaff => (1, "This address belongs to a staff account that is not a manager."),
            _ => throw new InvalidOperationException("Unexpected manager outcome.")
        };
        await output.WriteLineAsync(message);
        return code;
    }
}
