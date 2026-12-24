namespace WeCan.Application.Features.Discovery.Switches;

/// <summary>Answers whether an account may use Discovery, for operations that read no other data of it.</summary>
public interface IDiscoveryAccess
{
    /// <summary>Whether the account is active, has a birth date and is 18 or over.</summary>
    Task<bool> IsAllowedAsync(Guid userId, CancellationToken cancellationToken);
}
