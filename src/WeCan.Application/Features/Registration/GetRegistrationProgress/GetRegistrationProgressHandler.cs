namespace WeCan.Application.Features.Registration.GetRegistrationProgress;

/// <summary>Restores only the authenticated applicant's draft without renewing either deadline.</summary>
public sealed class GetRegistrationProgressHandler(ICurrentRegistration caller, IRegistrationProgressReader reader)
{
    /// <summary>Missing and stale credentials require the same fresh verification.</summary>
    public Task<RegistrationProgress?> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { } access
            ? reader.ReadAsync(access, cancellationToken)
            : Task.FromResult<RegistrationProgress?>(null);
    }
}
