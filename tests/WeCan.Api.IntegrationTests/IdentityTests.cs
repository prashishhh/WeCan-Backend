using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Infrastructure;
using WeCan.Infrastructure.Identity;
using Xunit;

namespace WeCan.Api.IntegrationTests;

[Collection(RegistrationDocuments.Name)]
public sealed class IdentityTests
{
    private static ServiceProvider CreateProvider(bool screening = true) => new ServiceCollection()
        .AddLogging()
        .AddInfrastructure(Environment.GetEnvironmentVariable("WECAN_TEST_WRITER")!,
            screening ? Environment.GetEnvironmentVariable("WECAN_TEST_BLOCKLIST") : null)
        .BuildServiceProvider(validateScopes: true);

    private static async Task AddDetailsAsync(AccountStore store, Guid id, int age = 25, string omit = "")
    {
        await store.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO wecan.user_profiles (user_id, display_name, full_name, date_of_birth)
            VALUES ({id}, 'Test', 'Synthetic Person', (now() AT TIME ZONE 'UTC')::date - make_interval(years => {age}));
            INSERT INTO wecan.user_consents (id, user_id, consent_document_id, action, recorded_at)
            SELECT gen_random_uuid(), {id}, id, CASE WHEN document_type = 'terms' THEN 1 ELSE 2 END, now()
            FROM wecan.consent_documents WHERE document_type IN ('terms', 'privacy') AND document_type <> {omit}
            """);
    }

    [Theory]
    [InlineData(true, "PasswordBlocked")]
    [InlineData(false, "PasswordScreeningUnavailable")]
    public async Task ScreeningIsRequiredForNewPasswordsAsync(bool screening, string expected)
    {
        await using var provider = CreateProvider(screening);
        await using var scope = provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var account = Account.ForRegistration("blocked");
        var result = await users.CreateAsync(account, "synthetic blocked value");
        Assert.Contains(result.Errors, error => error.Code == expected);
        Assert.Null(await users.FindByNameAsync("blocked"));
    }

    [Fact]
    public async Task HandleAloneCannotCommitAsync()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
            users.CreateAsync(Account.ForRegistration("handle.alone")));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
        await using var lookup = provider.CreateAsyncScope();
        Assert.Null(await lookup.ServiceProvider.GetRequiredService<UserManager<Account>>().FindByNameAsync("handle.alone"));
    }

    [Fact]
    public async Task LegacyUserCanUpdateWithoutAnInventedHandleAsync()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
        await using var transaction = await store.Database.BeginTransactionAsync();
        var user = Assert.IsType<Account>(await manager.FindByIdAsync("00000000-0000-0000-0000-000000000001"));
        Assert.Null(user.UserName);
        Assert.False(string.IsNullOrEmpty(user.SecurityStamp));
        var stamp = user.ConcurrencyStamp;
        Assert.False(string.IsNullOrEmpty(stamp));
        Assert.True((await manager.UpdateAsync(user)).Succeeded);
        Assert.NotEqual(stamp, user.ConcurrencyStamp);
        Assert.Null(user.UserName);
        Assert.True((await manager.SetUserNameAsync(user, "chosen.handle")).Succeeded);
        Assert.False((await manager.SetUserNameAsync(user, null)).Succeeded);
    }

    [Theory]
    [InlineData("handleonly")]
    [InlineData("held")]
    [InlineData("withdrawn")]
    [InlineData("credential")]
    [InlineData("profile")]
    [InlineData("underage")]
    [InlineData("terms")]
    [InlineData("privacy")]
    public async Task IncompleteRegistrationRollsBackAsync(string missing)
    {
        await using var provider = CreateProvider();
        var account = Account.ForRegistration($"missing.{missing}");
        await using (var scope = provider.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
            await using var transaction = await store.Database.BeginTransactionAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            Assert.True((await users.CreateAsync(account)).Succeeded);
            if (missing is not ("handleonly" or "credential"))
            {
                Assert.True((await users.AddLoginAsync(account, new UserLoginInfo("Apple", missing, "Apple"))).Succeeded);
            }

            if (missing is not ("handleonly" or "profile"))
            {
                await AddDetailsAsync(store, account.Id, missing == "underage" ? 17 : 25, missing);
            }

            if (missing == "held")
            {
                await store.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO wecan.username_holds VALUES ({account.UserName}, now() + interval '30 days')
                    """);
            }

            if (missing == "withdrawn")
            {
                await store.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO wecan.user_consents
                    SELECT gen_random_uuid(), {account.Id}, id, 4, now()
                    FROM wecan.consent_documents WHERE document_type = 'terms'
                    """);
            }

            var failure = await Assert.ThrowsAsync<PostgresException>(() => transaction.CommitAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
        }

        await using var lookup = provider.CreateAsyncScope();
        var manager = lookup.ServiceProvider.GetRequiredService<UserManager<Account>>();
        Assert.Null(await manager.FindByNameAsync(account.UserName!));
        Assert.Null(await manager.FindByLoginAsync("Apple", missing));
    }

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
                var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
                await using var transaction = await store.Database.BeginTransactionAsync();
                var account = Account.ForRegistration("contested");
                var result = await users.CreateAsync(account);
                if (result.Succeeded)
                {
                    Assert.True((await users.AddLoginAsync(account, new UserLoginInfo("Apple", account.Id.ToString(), "Apple"))).Succeeded);
                    await AddDetailsAsync(store, account.Id);
                    await transaction.CommitAsync();
                }
                else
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
        var account = Account.ForRegistration("test.user");
        account.Email = "Test@example.invalid";
        account.EmailConfirmed = true;
        await using (var scope = provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
            await using var transaction = await store.Database.BeginTransactionAsync();
            Assert.True((await manager.CreateAsync(account, password)).Succeeded);
            await AddDetailsAsync(store, account.Id, age: 18);
            await transaction.CommitAsync();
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
        Assert.False((await users.CreateAsync(Account.ForRegistration("test.user"))).Succeeded);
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
        var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
        await using var transaction = await store.Database.BeginTransactionAsync();
        var user = Account.ForRegistration($"length{length}");
        var result = await manager.CreateAsync(user, new string('a', length - 2) + " é");
        Assert.Equal(allowed, result.Succeeded);
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public async Task PasswordCountsUnicodeScalarsAsync(int length, bool allowed)
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
        await using var transaction = await store.Database.BeginTransactionAsync();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var password = new string('क', length - 2) + " 🦊";
        var result = await manager.CreateAsync(Account.ForRegistration($"unicode{length}"), password);
        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public async Task DuplicateVerifiedContactFailsAsync()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
        await using var transaction = await store.Database.BeginTransactionAsync();
        static Account NewUser(string name)
        {
            var user = Account.ForRegistration(name);
            user.Email = name == "one" ? "same@example.invalid" : "SAME@example.invalid";
            user.EmailConfirmed = true;
            return user;
        }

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
