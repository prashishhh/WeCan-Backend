using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.GetSignInPage;

/// <summary>
/// Prepares the sign-in form. Reads nothing from the database, so showing the form reveals nothing about accounts.
/// </summary>
public sealed class GetSignInPageHandler(IPhoneNumberParser phoneNumbers)
{
    /// <summary>Runs the operation.</summary>
    /// <remarks>
    /// A hint is used only when it is a well-formed email address or international mobile number, normalized as
    /// registration stores it. Anything else leaves the field empty.
    /// </remarks>
    public Task<SignInPage> HandleAsync(GetSignInPageQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        var hint = query.LoginHint is { } typed && typed.Contains('@', StringComparison.Ordinal)
            ? EmailDestination.TryCreate(typed)?.Address
            : phoneNumbers.TryParse(query.LoginHint)?.Number;
        return Task.FromResult(new SignInPage(hint));
    }
}
