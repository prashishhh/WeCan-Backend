using Npgsql;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Chooses, per service scope, which database role a <see cref="TokenStore"/> connects as.
/// </summary>
/// <remarks>
/// Requests always use the serving role, which cannot change clients or scopes. Only
/// <see cref="TokenClientRegistration"/> switches its own scope to the registration role, before the context is
/// created, to write the reviewed client definition.
/// </remarks>
internal sealed class TokenDatabase(TokenDataSources sources)
{
    /// <summary>The data source the next <see cref="TokenStore"/> in this scope connects with.</summary>
    public NpgsqlDataSource Current { get; private set; } = sources.Serving;

    /// <summary>Switches this scope to the role that may register clients and scopes.</summary>
    public void UseClientRegistration() => Current = sources.ClientRegistration;
}

/// <summary>The two token database roles, created once per process.</summary>
/// <param name="Serving">Role <c>wecan_tokens</c>: reads clients and scopes, manages authorizations and tokens.</param>
/// <param name="ClientRegistration">Role <c>wecan_token_clients</c>: writes clients and scopes only.</param>
internal sealed record TokenDataSources(NpgsqlDataSource Serving, NpgsqlDataSource ClientRegistration);
