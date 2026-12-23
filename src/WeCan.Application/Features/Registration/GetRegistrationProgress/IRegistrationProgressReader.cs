namespace WeCan.Application.Features.Registration.GetRegistrationProgress;

/// <summary>Reads the saved draft and published document references in one consistent snapshot.</summary>
public interface IRegistrationProgressReader
{
    /// <summary>Returns null if the credential no longer authorizes this draft.</summary>
    Task<RegistrationProgress?> ReadAsync(RegistrationAccess access, CancellationToken cancellationToken);
}
