using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using WeCan.Api.Features.Registration.Cleanup;
using WeCan.Application.Features.Registration.Cleanup;
using WeCan.Infrastructure;
using WeCan.Infrastructure.Features.Registration.Cleanup;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Every row is arranged with database-clock times, the clock cleanup uses. Other test hosts run cleanup in the
/// background too, so the tests check which of their own rows remain rather than the reported counts.
/// </summary>
public sealed class RegistrationCleanupTests
{
    private static readonly string Writer = Environment.GetEnvironmentVariable("WECAN_TEST_WRITER")!;
    private static readonly string Owner = Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!;

    [Fact]
    public async Task ExpiredRecordsGoAndLiveRecordsStayAsync()
    {
        var expired = Guid.NewGuid();
        var withinGrace = Guid.NewGuid();
        var live = Guid.NewGuid();
        var ids = Enumerable.Range(0, 9).Select(_ => Guid.NewGuid()).ToArray();
        var key = NewKey();
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.pending_registrations (id, method, destination, created_at, expires_at, verified_at)
            VALUES ($1, 1, 'gone@example.invalid', now() - interval '26 hours', now() - interval '2 hours',
                    now() - interval '25 hours'),
                   ($2, 1, 'grace@example.invalid', now() - interval '24 hours 30 minutes',
                    now() - interval '30 minutes', NULL),
                   ($3, 1, 'live@example.invalid', now() - interval '4 hours', now() + interval '20 hours',
                    now() - interval '3 hours')
            """, expired, withinGrace, live);
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.verification_challenges
                (id, pending_registration_id, user_id, purpose, destination_key, code_verifier, created_at, expires_at)
            VALUES ($1, $4, NULL, 1, $6, $6, now() - interval '26 hours', now() - interval '25 hours'),
                   ($2, $5, NULL, 1, $6, $6, now() - interval '4 hours', now() - interval '3 hours'),
                   ($3, NULL, '00000000-0000-0000-0000-000000000003', 2, $6, $6,
                    now() - interval '3 hours', now() - interval '2 hours')
            """, ids[0], ids[1], ids[2], expired, live, key);
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.registration_tokens (id, pending_registration_id, token_verifier, issued_at, expires_at)
            VALUES ($1, $3, $5, now() - interval '3 hours', now() - interval '2 hours 30 minutes'),
                   ($2, $4, $6, now() - interval '25 hours', now() - interval '24 hours 30 minutes')
            """, ids[3], ids[4], live, expired, NewKey(), NewKey());
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.verification_sends (id, destination_key, sent_at)
            VALUES ($1, $3, now() - interval '26 hours'), ($2, $3, now() - interval '24 hours')
            """, ids[5], ids[6], key);
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.user_security_events (id, event_type, created_at)
            VALUES ($1, 'test.retention', now() - interval '181 days'),
                   ($2, 'test.retention', now() - interval '179 days')
            """, ids[7], ids[8]);
        var idempotencyGone = NewKey();
        var idempotencyKept = NewKey();
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.registration_idempotency (key_verifier, request_fingerprint, claimed_at, expires_at)
            VALUES ($1, $1, now() - interval '26 hours', now() - interval '2 hours'),
                   ($2, $2, now() - interval '24 hours 30 minutes', now() - interval '30 minutes')
            """, idempotencyGone, idempotencyKept);

        await using var provider = CleanupProvider();
        await RunUntilDoneAsync(provider);

        // Past the deadline and the grace period: removed, with everything that belongs to the draft.
        Assert.False(await ExistsAsync("pending_registrations", "id", expired));
        Assert.False(await ExistsAsync("verification_challenges", "id", ids[0]));
        Assert.False(await ExistsAsync("registration_tokens", "id", ids[4]));
        Assert.False(await ExistsAsync("verification_challenges", "id", ids[2]));
        Assert.False(await ExistsAsync("registration_tokens", "id", ids[3]));
        Assert.False(await ExistsAsync("verification_sends", "id", ids[5]));
        Assert.False(await ExistsAsync("user_security_events", "id", ids[7]));
        Assert.False(await ExistsAsync("registration_idempotency", "key_verifier", idempotencyGone));

        // Live, inside the grace period, or still needed for quotas, resumption or audit: kept.
        Assert.True(await ExistsAsync("pending_registrations", "id", withinGrace));
        Assert.True(await ExistsAsync("pending_registrations", "id", live));
        Assert.True(await ExistsAsync("verification_challenges", "id", ids[1]));
        Assert.True(await ExistsAsync("verification_sends", "id", ids[6]));
        Assert.True(await ExistsAsync("user_security_events", "id", ids[8]));
        Assert.True(await ExistsAsync("registration_idempotency", "key_verifier", idempotencyKept));
    }

    [Fact]
    public async Task ExpiredProviderTicketsAndHandoffCodesGoAsync()
    {
        var draft = Guid.NewGuid();
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.pending_registrations
                (id, method, login_provider, provider_key, created_at, expires_at, verified_at)
            VALUES ($1, 3, 'Google', $2, now() - interval '3 hours', now() + interval '21 hours',
                    now() - interval '3 hours')
            """, draft, "cleanup-" + Guid.NewGuid().ToString("N"));
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.external_sign_in_tickets
                (id, ticket_verifier, request_binding, login_provider, provider_key, created_at, expires_at)
            VALUES ($1, $3, $5, 'Google', 'cleanup-subject', now() - interval '3 hours',
                    now() - interval '3 hours' + interval '5 minutes'),
                   ($2, $4, $5, 'Google', 'cleanup-subject', now() - interval '20 minutes',
                    now() - interval '15 minutes')
            """, ids[0], ids[1], NewKey(), NewKey(), NewKey());
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.registration_handoffs
                (id, pending_registration_id, code_verifier, code_challenge, created_at, expires_at)
            VALUES ($1, $3, $4, 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM', now() - interval '3 hours',
                    now() - interval '3 hours' + interval '2 minutes'),
                   ($2, $3, $5, 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM', now() - interval '20 minutes',
                    now() - interval '18 minutes')
            """, ids[2], ids[3], draft, NewKey(), NewKey());

        await using var provider = CleanupProvider();
        await RunUntilDoneAsync(provider);

        Assert.False(await ExistsAsync("external_sign_in_tickets", "id", ids[0]));
        Assert.False(await ExistsAsync("registration_handoffs", "id", ids[2]));
        Assert.True(await ExistsAsync("external_sign_in_tickets", "id", ids[1]));
        Assert.True(await ExistsAsync("registration_handoffs", "id", ids[3]));
        Assert.True(await ExistsAsync("pending_registrations", "id", draft));
    }

    [Fact]
    public async Task EndedAccountChoicesAndUnlinkedAppleTokensGoAsync()
    {
        await using var api = new SignInApi();
        var (_, userId) = await api.RegisterAsync();
        var choices = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.deletion_cancellations (id, user_id, token_hash, created_at, expires_at)
            VALUES ($1, $3, $4, now() - interval '3 hours', now() - interval '3 hours' + interval '5 minutes'),
                   ($2, $3, $5, now() - interval '1 minute', now() + interval '4 minutes')
            """, choices[0], choices[1], userId, NewKey(), NewKey());
        var reactivations = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.reactivation_choices (id, user_id, token_hash, created_at, expires_at)
            VALUES ($1, $3, $4, now() - interval '3 hours', now() - interval '3 hours' + interval '5 minutes'),
                   ($2, $3, $5, now() - interval '1 minute', now() + interval '4 minutes')
            """, reactivations[0], reactivations[1], userId, NewKey(), NewKey());
        var visits = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.account_page_visits (id, user_id, token_hash, created_at, expires_at)
            VALUES ($1, $3, $4, now() - interval '3 hours', now() - interval '3 hours' + interval '15 minutes'),
                   ($2, $3, $5, now() - interval '1 minute', now() + interval '14 minutes')
            """, visits[0], visits[1], userId, NewKey(), NewKey());
        var unlinked = "cleanup-" + Guid.NewGuid().ToString("N");
        var recent = "cleanup-" + Guid.NewGuid().ToString("N");
        var linked = "cleanup-" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.apple_refresh_tokens (provider_key, token_ciphertext, updated_at)
            VALUES ($1, $4, now() - interval '26 hours'), ($2, $4, now() - interval '1 hour'),
                   ($3, $4, now() - interval '26 hours')
            """, unlinked, recent, linked,
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.user_logins (login_provider, provider_key, provider_display_name, user_id)
            VALUES ('Apple', $1, 'Apple', $2)
            """, linked, userId);

        await using var provider = CleanupProvider();
        await RunUntilDoneAsync(provider);

        // An ended choice goes; a live one stays until it ends.
        Assert.False(await ExistsAsync("deletion_cancellations", "id", choices[0]));
        Assert.True(await ExistsAsync("deletion_cancellations", "id", choices[1]));
        Assert.False(await ExistsAsync("reactivation_choices", "id", reactivations[0]));
        Assert.True(await ExistsAsync("reactivation_choices", "id", reactivations[1]));
        Assert.False(await ExistsAsync("account_page_visits", "id", visits[0]));
        Assert.True(await ExistsAsync("account_page_visits", "id", visits[1]));

        // A token whose identity never signed up goes once a draft could no longer finish; a linked one stays.
        Assert.False(await ExistsAsync("apple_refresh_tokens", "provider_key", unlinked));
        Assert.True(await ExistsAsync("apple_refresh_tokens", "provider_key", recent));
        Assert.True(await ExistsAsync("apple_refresh_tokens", "provider_key", linked));
    }

    [Fact]
    public async Task OnlyOneServerCleansAtATimeAsync()
    {
        var expired = Guid.NewGuid();
        await ExecuteAsync(Writer, """
            INSERT INTO wecan.pending_registrations (id, method, destination, created_at, expires_at)
            VALUES ($1, 1, 'held@example.invalid', now() - interval '27 hours', now() - interval '3 hours')
            """, expired);
        await using var provider = CleanupProvider();
        await using (var holder = new NpgsqlConnection(Owner))
        {
            // Another server mid-batch: it holds the transaction-level lock until it commits.
            await holder.OpenAsync();
            await using var transaction = await holder.BeginTransactionAsync();
            await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended($1, 0))",
                holder, transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = PostgresRegistrationCleanup.RunLock });
            await command.ExecuteNonQueryAsync();

            await using var scope = provider.CreateAsyncScope();
            Assert.Null(await scope.ServiceProvider.GetRequiredService<IRegistrationCleanup>()
                .PurgeAsync(CancellationToken.None));
            Assert.True(await ExistsAsync("pending_registrations", "id", expired));
        }

        await RunUntilDoneAsync(provider);
        Assert.False(await ExistsAsync("pending_registrations", "id", expired));
    }

    [Fact]
    public async Task AFailedPassNeverStopsTheApiAsync()
    {
        await using var api = new RegistrationApi();
        var socket = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await using var offline = api.Host.WithWebHostBuilder(builder => builder
            .UseSetting("RegistrationCleanup:Enabled", "true")
            .UseSetting("ConnectionStrings:WeCanCleanup",
                $"Host={socket};Database=postgres;Username=wecan_cleanup;Timeout=1"));
        using var client = offline.CreateClient();
        var service = offline.Services.GetServices<IHostedService>().OfType<RegistrationCleanupService>().Single();
        await service.RunOnceAsync(CancellationToken.None);

        // The host keeps serving requests after the failed passes.
        await AuthenticateAsync(api, client);
        using var progress = await ProgressAsync(client);
        Assert.Equal(HttpStatusCode.OK, progress.StatusCode);
    }

    // A random 32-byte value, the length every stored verifier has.
    private static byte[] NewKey() => System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);

    private static ServiceProvider CleanupProvider() => new ServiceCollection()
        .AddRegistrationCleanup(Environment.GetEnvironmentVariable("WECAN_TEST_CLEANUP")!)
        .BuildServiceProvider(validateScopes: true);

    // Background passes of other test hosts can hold the run lock briefly. Retry until this pass runs.
    private static async Task RunUntilDoneAsync(ServiceProvider provider)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            await using var scope = provider.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<IRegistrationCleanup>()
                    .PurgeAsync(CancellationToken.None) is not null)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("Another cleanup pass held the lock for too long.");
    }

    private static async Task<bool> ExistsAsync(string table, string key, object value)
    {
        await using var connection = new NpgsqlConnection(Owner);
        await connection.OpenAsync();
        // Table and key names come from the constant arguments above, never input.
        await using var command = new NpgsqlCommand(
            $"SELECT EXISTS (SELECT FROM wecan.{table} WHERE {key} = $1)", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = value });
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task ExecuteAsync(string connectionString, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        await command.ExecuteNonQueryAsync();
    }
}
