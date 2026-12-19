using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace WeCan.Infrastructure.Identity;

internal sealed class AccountStore(DbContextOptions<AccountStore> options)
    : IdentityUserContext<Account, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("wecan");
        builder.Entity<Account>().ToTable("users");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        foreach (var entity in builder.Model.GetEntityTypes())
        {
            foreach (var column in entity.GetProperties())
            {
                column.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
            }
        }

        var accounts = builder.Entity<Account>();
        accounts.Property(user => user.Id).ValueGeneratedNever();
        accounts.Property(user => user.UserName).HasColumnName("username").HasMaxLength(30);
        accounts.Property(user => user.NormalizedUserName).HasColumnName("normalized_username").HasMaxLength(30);
        accounts.HasIndex(user => user.NormalizedEmail).IsUnique();
        accounts.HasIndex(user => user.PhoneNumber).IsUnique();
        builder.Entity<IdentityUserLogin<Guid>>().HasIndex(login => new { login.UserId, login.LoginProvider }).IsUnique();
    }
}
