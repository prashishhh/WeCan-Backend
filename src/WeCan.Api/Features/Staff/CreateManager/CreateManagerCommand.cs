using WeCan.Application.Features.Staff.CreateManager;

namespace WeCan.Api.Features.Staff.CreateManager;

/// <summary>
/// The server command <c>create-manager --email … --name … --username …</c>, which creates the first manager or gives the
/// only manager a new invitation. <c>--no-account true</c> replaces the username for somebody without a WeCan account. It uses the configuration of the API and never starts the web server.
/// </summary>
internal static class CreateManagerCommand
{
    /// <summary>The first argument that selects the command.</summary>
    public const string Name = "create-manager";

    private const string Usage =
        "Usage: create-manager --email <address> --name \"<name>\" (--username <username> | --no-account true).";

    /// <summary>Runs the command and returns the exit code: 0 when a link was made.</summary>
    /// <param name="services">The services of the API.</param>
    /// <param name="email">The value of <c>--email</c>.</param>
    /// <param name="name">The value of <c>--name</c>.</param>
    /// <param name="username">The value of <c>--username</c>.</param>
    /// <param name="noAccount">The value of <c>--no-account</c>. Only <c>true</c> counts.</param>
    /// <param name="output">Where the link is written, once, for the person at the server.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    public static async Task<int> RunAsync(IServiceProvider services, string? email, string? name,
        string? username, string? noAccount, TextWriter output, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<CreateManagerHandler>() is not { } handler)
        {
            await output.WriteLineAsync("Staff accounts need TokenServer:Enabled.");
            return 1;
        }

        var (code, message) = await handler.HandleAsync(email, name, username, noAccount == "true", cancellationToken) switch
        {
            CreateManagerResult.Ready ready => (0,
                $"Open this link within 48 hours to set up the manager account. Share it with nobody.\n{ready.Link.AbsoluteUri}"),
            CreateManagerResult.Invalid => (1,
                $"{Usage} The address or the name is not usable."),
            CreateManagerResult.AccountUnanswered => (1,
                $"{Usage} Give the manager's own WeCan username, or say that they have no account."),
            CreateManagerResult.UnknownUsername => (1, "No WeCan account has this username."),
            CreateManagerResult.ManagerExists => (1,
                "Another manager can already sign in. Ask that manager for an invitation in the dashboard."),
            CreateManagerResult.AlreadyStaff => (1,
                "This address belongs to a staff account that is not a manager, or the username to a staff account."),
            _ => throw new InvalidOperationException("Unexpected manager outcome.")
        };
        await output.WriteLineAsync(message);
        return code;
    }
}
