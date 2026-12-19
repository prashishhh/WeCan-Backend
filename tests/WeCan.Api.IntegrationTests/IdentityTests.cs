using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Infrastructure;
using WeCan.Infrastructure.Identity;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class IdentityTests
{
    private static ServiceProvider CreateProvider() => new ServiceCollection()
        .AddLogging()
        .AddInfrastructure(Environment.GetEnvironmentVariable("WECAN_TEST_WRITER")!)
        .BuildServiceProvider(validateScopes: true);

    [Fact]
    public async Task ConcurrentUsernameClaimsHaveOneWinnerAsync()
    {
        await using var provider = CreateProvider();
        async Task<bool> ClaimAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            try
            {
                var result = await users.CreateAsync(new Account { UserName = "contested" });
                if (!result.Succeeded)
                {
                    Assert.Contains(result.Errors, error => error.Code == "DuplicateUserName");
                }

                return result.Succeeded;
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return false;
            }
        }

        var results = await Task.WhenAll(ClaimAsync(), ClaimAsync());
        Assert.Single(results, won => won);
    }

    [Fact]
    public async Task IdentityRoundTripAsync()
    {
        await using var provider = CreateProvider();
        var password = $"test only {Guid.NewGuid()}";
        var account = new Account { UserName = "test.user", Email = "Test@example.invalid", EmailConfirmed = true };
        await using (var scope = provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            Assert.True((await manager.CreateAsync(account, password)).Succeeded);
            Assert.True((await manager.AddLoginAsync(account, new UserLoginInfo("Google", "synthetic", "Google"))).Succeeded);
        }

        await using var lookup = provider.CreateAsyncScope();
        var users = lookup.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var stored = Assert.IsType<Account>(await users.FindByNameAsync("TEST.USER"));
        Assert.Equal(account.Id, stored.Id);
        Assert.Equal(7, stored.Id.Version);
        Assert.Equal(stored.Id, (await users.FindByEmailAsync("test@example.invalid"))?.Id);
        Assert.Equal(stored.Id, (await users.FindByLoginAsync("Google", "synthetic"))?.Id);
        Assert.NotEqual(password, stored.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(stored, password));
        Assert.False(await users.CheckPasswordAsync(stored, password + "x"));
        Assert.False((await users.CreateAsync(new Account { UserName = "test.user" })).Succeeded);
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public async Task PasswordLengthAsync(int length, bool allowed)
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var user = new Account { UserName = $"length{length}" };
        var result = await manager.CreateAsync(user, new string('a', length - 2) + " é");
        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public async Task DuplicateVerifiedContactFailsAsync()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        Account NewUser(string name) => new()
        {
            UserName = name,
            Email = name == "one" ? "same@example.invalid" : "SAME@example.invalid",
            EmailConfirmed = true
        };
        Assert.True((await manager.CreateAsync(NewUser("one"))).Succeeded);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => manager.CreateAsync(NewUser("two")));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Theory]
    [InlineData("SELECT password_hash FROM wecan.users")]
    [InlineData("SELECT email FROM wecan.users")]
    [InlineData("SELECT date_of_birth FROM wecan.user_profiles")]
    [InlineData("SELECT full_name FROM wecan.user_profiles")]
    [InlineData("SELECT code_verifier FROM wecan.verification_challenges")]
    public async Task ProfileReaderCannotReadPrivateDataAsync(string sql)
    {
        await using var db = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_DATABASE")!);
        await using var command = db.CreateCommand(sql);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
    }
}
