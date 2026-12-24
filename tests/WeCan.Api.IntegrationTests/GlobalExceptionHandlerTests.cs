using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WeCan.Api.Common;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Infrastructure.Identity;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Unhandled failures through the real pipeline: what the client sees, how failures are classified, and that each
/// is logged once with no message, value or personal data, by the API or by the framework.
/// </summary>
public sealed class GlobalExceptionHandlerTests
{
    // Planted in every failure's message and detail. It must never reach a response or any log entry.
    private const string Secret = "leaked.person@example.com";

    [Fact]
    public async Task UnexpectedFailureReturnsServerErrorWithoutDetailsAsync()
    {
        await using var api = new FailingApi(new InvalidOperationException($"Draft for {Secret} is broken."));

        using var response = await api.StartAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(response.Headers.Contains("Retry-After"));
        var body = await AssertSanitizedProblemAsync(response, "server_error");
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
        var entry = Assert.Single(api.Logs.AtLeast(LogLevel.Warning), e => e.Category == HandlerCategory);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains(nameof(InvalidOperationException), entry.Text, StringComparison.Ordinal);
        Assert.Contains(nameof(StartRegistrationHandler), entry.Text, StringComparison.Ordinal);
        Assert.Contains("api/v1/registration/start", entry.Text, StringComparison.Ordinal);
        api.Logs.AssertLoggedOnceWithoutSecrets();
    }

    [Fact]
    public async Task TransientDatabaseFailureAsksTheClientToRetryAsync()
    {
        // The shape Entity Framework Core gives a lost connection when no retrying strategy is configured.
        await using var api = new FailingApi(new InvalidOperationException(
            "An exception has been raised that is likely due to a transient failure.",
            new NpgsqlException($"Connection for {Secret} lost.", new SocketException())));

        using var response = await api.StartAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        await AssertSanitizedProblemAsync(response, "service_unavailable");
        var entry = Assert.Single(api.Logs.AtLeast(LogLevel.Warning), e => e.Category == HandlerCategory);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("npgsql_connection", entry.Text, StringComparison.Ordinal);
        api.Logs.AssertLoggedOnceWithoutSecrets();
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure, HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(PostgresErrorCodes.DeadlockDetected, HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(PostgresErrorCodes.TooManyConnections, HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(PostgresErrorCodes.CannotConnectNow, HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(PostgresErrorCodes.ConnectionFailure, HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(PostgresErrorCodes.QueryCanceled, HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(PostgresErrorCodes.InsufficientPrivilege, HttpStatusCode.InternalServerError, "server_error")]
    [InlineData(PostgresErrorCodes.UniqueViolation, HttpStatusCode.InternalServerError, "server_error")]
    [InlineData(PostgresErrorCodes.UndefinedTable, HttpStatusCode.InternalServerError, "server_error")]
    public async Task DatabaseErrorsAreClassifiedBySqlStateAsync(string sqlState, HttpStatusCode status, string code)
    {
        await using var api = new FailingApi(new PostgresException($"Row for {Secret} failed.", "ERROR", "ERROR",
            sqlState, detail: $"Key (normalized_email)=({Secret}) already exists."));

        using var response = await api.StartAsync();

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(status == HttpStatusCode.ServiceUnavailable, response.Headers.Contains("Retry-After"));
        await AssertSanitizedProblemAsync(response, code);
        var entry = Assert.Single(api.Logs.AtLeast(LogLevel.Warning), e => e.Category == HandlerCategory);
        Assert.Contains($"({sqlState},", entry.Text, StringComparison.Ordinal);
        api.Logs.AssertLoggedOnceWithoutSecrets();
    }

    [Fact]
    public async Task DatabaseTimeoutIsReportedAsATimeoutAsync()
    {
        await using var api = new FailingApi(new NpgsqlException($"Timeout for {Secret}.", new TimeoutException()));

        using var response = await api.StartAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        await AssertSanitizedProblemAsync(response, "service_unavailable");
        var entry = Assert.Single(api.Logs.AtLeast(LogLevel.Warning), e => e.Category == HandlerCategory);
        Assert.StartsWith("Server-side timeout", entry.Text, StringComparison.Ordinal);
        api.Logs.AssertLoggedOnceWithoutSecrets();
    }

    [Fact]
    public async Task ServerSideCancellationIsATimeoutNotAClientCancellationAsync()
    {
        // The client is still waiting, so this cancellation came from a time limit inside the server.
        await using var api = new FailingApi(new OperationCanceledException($"Gave up on {Secret}."));

        using var response = await api.StartAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await AssertSanitizedProblemAsync(response, "service_unavailable");
        var entry = Assert.Single(api.Logs.AtLeast(LogLevel.Warning), e => e.Category == HandlerCategory);
        Assert.StartsWith("Server-side timeout", entry.Text, StringComparison.Ordinal);
        api.Logs.AssertLoggedOnceWithoutSecrets();
    }

    [Fact]
    public async Task ClientCancellationIsNeitherAnErrorNorAWarningAsync()
    {
        await using var api = new FailingApi(failure: null);
        using var client = api.CreateClient();
        using var cancel = new CancellationTokenSource();

        var request = RegistrationApi.StartAsync(client, "someone@example.com", cancellationToken: cancel.Token);
        await api.Drafts.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        // The middleware recognizes an abandoned request before any handler runs: 499, Debug, no exception object.
        var entry = await api.Logs.WaitForAsync(e => e.Text.Contains("StatusCode: 499", StringComparison.Ordinal));
        Assert.Contains("api/v1/registration/start", entry.Text, StringComparison.Ordinal);
        Assert.Contains(api.Logs.Entries, e => e.Level == LogLevel.Debug
            && e.Text == "The request was aborted by the client.");
        Assert.Empty(api.Logs.AtLeast(LogLevel.Warning));
        Assert.All(api.Logs.Entries, e => Assert.Null(e.Exception));
    }

    [Fact]
    public async Task ClientCancellationWritesNoResponseBodyAsync()
    {
        await using var api = new FailingApi(failure: null);
        _ = api.CreateClient();
        var handler = api.Services.GetServices<IExceptionHandler>().OfType<GlobalExceptionHandler>().Single();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = new DefaultHttpContext { RequestAborted = aborted.Token, RequestServices = api.Services };
        context.Response.Body = new MemoryStream();

        Assert.True(await handler.TryHandleAsync(context, new TaskCanceledException(Secret), CancellationToken.None));

        Assert.Equal(GlobalExceptionHandler.ClientClosedRequest, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
        Assert.False(context.Response.Headers.ContainsKey("Retry-After"));
    }

    [Fact]
    public async Task EntityFrameworkFailuresAreNotLoggedAgainAsync()
    {
        // A real failing command through Entity Framework Core on the real database. Its own error events would log
        // the failure a second time with the database message, which here quotes the planted value.
        await using var api = new FailingApi(failure: null);
        _ = api.CreateClient();
        await using var scope = api.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<AccountStore>();

        var failure = await Assert.ThrowsAsync<PostgresException>(() =>
            store.Database.ExecuteSqlRawAsync($"SELECT '{Secret}'::uuid"));

        Assert.Equal(PostgresErrorCodes.InvalidTextRepresentation, failure.SqlState);
        Assert.DoesNotContain(api.Logs.AtLeast(LogLevel.Information), e =>
            e.Category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        // Debug entries echo this test's own SQL, which carries the value as a literal; the application always sends
        // values as parameters, which are never logged. Production logs start at Information.
        Assert.DoesNotContain(api.Logs.AtLeast(LogLevel.Information), e => e.Exception is not null
            || e.Text.Contains(Secret, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BusinessCodesAreKeptAsync()
    {
        // The default sender reports delivery as unavailable: a business 503 with its own code and no Retry-After.
        await using var host = ApiPolicyTests.CreateHost();
        using var client = host.CreateClient();

        using var response = await RegistrationApi.StartAsync(client, "business-code@example.com");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.False(response.Headers.Contains("Retry-After"));
        Assert.Equal("delivery_unavailable",
            JsonNode.Parse(await response.Content.ReadAsStringAsync())!["code"]!.GetValue<string>());
    }

    private const string HandlerCategory = "WeCan.Api.Common.GlobalExceptionHandler";

    private static async Task<string> AssertSanitizedProblemAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        var problem = JsonNode.Parse(body)!.AsObject();
        Assert.Equal(code, problem["code"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(problem["traceId"]!.GetValue<string>()));
        Assert.Equal(["code", "status", "title", "traceId", "type"], problem.Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Secret, body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        return body;
    }

    /// <summary>The real API with a draft store that fails, and every log entry captured at every level.</summary>
    private sealed class FailingApi : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> root = ApiPolicyTests.CreateHost();
        private readonly WebApplicationFactory<Program> host;

        public FailingApi(Exception? failure)
        {
            Drafts = new FailingDrafts(failure);
            host = root.WithWebHostBuilder(builder => builder
                .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs))
                .ConfigureTestServices(services => services.AddScoped<IRegistrationDrafts>(_ => Drafts)));
        }

        public FailingDrafts Drafts { get; }

        public CapturedLogs Logs { get; } = new();

        public IServiceProvider Services => host.Services;

        public HttpClient CreateClient() => host.CreateClient();

        public async Task<HttpResponseMessage> StartAsync()
        {
            using var client = host.CreateClient();
            return await RegistrationApi.StartAsync(client, "failure@example.com");
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await root.DisposeAsync();
        }
    }

    /// <summary>Throws the given failure, or waits for cancellation when there is none.</summary>
    private sealed class FailingDrafts(Exception? failure) : IRegistrationDrafts
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<TimeSpan?> TryCreateAsync(NewRegistration registration, CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            if (failure is not null)
            {
                throw failure;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return null;
        }
    }

    internal sealed record LogEntry(string Category, LogLevel Level, string Text, Exception? Exception);

    /// <summary>Records every entry from every category, including the framework's.</summary>
    internal sealed class CapturedLogs : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> entries = new();

        public IReadOnlyCollection<LogEntry> Entries => entries;

        public IEnumerable<LogEntry> AtLeast(LogLevel level) => entries.Where(e => e.Level >= level
            // The test server has no key store and no request size limits, which the framework reports as warnings
            // on every host or request. Neither happens on Kestrel.
            && !e.Category.StartsWith("Microsoft.AspNetCore.DataProtection", StringComparison.Ordinal)
            && !e.Text.StartsWith("A request body size limit could not be applied.", StringComparison.Ordinal));

        /// <summary>
        /// Asserts that the failure produced one entry at Warning or above, from the handler, and that no entry from
        /// any category carries an exception object or the planted value.
        /// </summary>
        public void AssertLoggedOnceWithoutSecrets()
        {
            Assert.Single(AtLeast(LogLevel.Warning));
            Assert.All(entries, e =>
            {
                Assert.Null(e.Exception);
                Assert.DoesNotContain(Secret, e.Text, StringComparison.OrdinalIgnoreCase);
            });
        }

        public async Task<LogEntry> WaitForAsync(Func<LogEntry, bool> match)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                if (entries.FirstOrDefault(match) is { } entry)
                {
                    return entry;
                }

                await Task.Delay(50);
            }

            throw new TimeoutException("The expected log entry was not written.");
        }

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Logger(CapturedLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), exception));
        }
    }
}
