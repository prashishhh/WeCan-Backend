using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.CreateManager;

/// <summary>
/// Creates the first manager. It runs from a command on the server, because nobody can invite before a manager exists.
/// </summary>
/// <remarks>
/// It refuses once another manager can sign in, so access to the server is not a second way into the dashboard. For the
/// only manager's own address it gives a new invitation, which is the way back after that manager loses their phone.
/// </remarks>
public sealed class CreateManagerHandler(IStaffAccounts accounts, StaffInvitationIssuer issuer, TimeProvider clock)
{
    /// <summary>Runs the operation. The link is returned to the person at the server and is not emailed.</summary>
    public async Task<CreateManagerResult> HandleAsync(string? emailInput, string? nameInput,
        string? usernameInput, bool hasNoAccount, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (EmailDestination.TryCreate(emailInput) is not { } email || StaffName.TryCreate(nameInput) is not { } name)
        {
            return new CreateManagerResult.Invalid();
        }

        // Cases about the manager's own account must reach somebody else, so the question is never left open.
        var username = Username.TryCreate(usernameInput);
        if ((username is null) != hasNoAccount || (usernameInput is not null && username is null))
        {
            return new CreateManagerResult.AccountUnanswered();
        }

        var (token, verifier) = issuer.Create();
        return await accounts.CreateManagerAsync(email, name, username, verifier, clock.GetUtcNow(),
            cancellationToken) switch
        {
            FirstManagerOutcome.Created or FirstManagerOutcome.Reset => new CreateManagerResult.Ready(issuer.Link(token)),
            FirstManagerOutcome.ManagerExists => new CreateManagerResult.ManagerExists(),
            FirstManagerOutcome.AlreadyStaff => new CreateManagerResult.AlreadyStaff(),
            FirstManagerOutcome.UnknownUsername => new CreateManagerResult.UnknownUsername(),
            _ => throw new InvalidOperationException("Unexpected manager outcome.")
        };
    }
}
