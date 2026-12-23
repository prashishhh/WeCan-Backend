namespace WeCan.Application.Features.Registration;

/// <summary>Resolves the verified registration credential for the current request.</summary>
public interface ICurrentRegistration
{
    /// <summary>Returns null when the dedicated registration scheme did not authenticate the caller.</summary>
    RegistrationAccess? GetAccess();
}

/// <summary>Server-side identifiers for one draft and its current credential. Contains no bearer secret.</summary>
public sealed record RegistrationAccess(Guid DraftId, Guid TokenId);
