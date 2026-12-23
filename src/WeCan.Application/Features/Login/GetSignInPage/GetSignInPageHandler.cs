using System.Diagnostics.CodeAnalysis;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.GetSignInPage;

/// <summary>
/// Prepares the sign-in form. Reads nothing from the database, so showing the form reveals nothing about accounts.
/// </summary>
public sealed class GetSignInPageHandler
{
    /// <summary>Runs the operation.</summary>
    /// <remarks>
    /// A hint is used only when it is a well-formed address, normalized as registration stores it. Anything else
    /// leaves the field empty.
    /// </remarks>
    [SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Controllers receive every operation as an injected handler instance, as the route policy test requires.")]
    public Task<SignInPage> HandleAsync(GetSignInPageQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new SignInPage(EmailDestination.TryCreate(query.LoginHint)?.Address));
    }
}
