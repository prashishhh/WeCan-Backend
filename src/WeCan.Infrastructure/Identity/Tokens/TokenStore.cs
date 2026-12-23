using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Entity Framework Core context for the OpenIddict stores: clients, scopes, authorizations and token entries.
/// </summary>
/// <remarks>
/// Kept apart from <see cref="AccountStore"/> so that each runs as its own least-privilege database role: the account
/// context reads profiles, while this one can only reach the <c>openiddict_*</c> tables created by migration 011.
/// The schema is created by that reviewed migration, never by Entity Framework Core.
/// </remarks>
internal sealed class TokenStore(DbContextOptions<TokenStore> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("wecan");
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            // OpenIddictEntityFrameworkCoreApplication`1 becomes openiddict_applications, and so on.
            var name = entity.ClrType.Name;
            name = name[..name.IndexOf('`', StringComparison.Ordinal)]
                .Replace("OpenIddictEntityFrameworkCore", string.Empty, StringComparison.Ordinal);
            entity.SetTableName($"openiddict_{JsonNamingPolicy.SnakeCaseLower.ConvertName(name)}s");
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
            }
        }
    }
}
