using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// The real API on the disposable PostgreSQL cluster, with a recording email sender and a controllable clock.
/// </summary>
internal sealed class RegistrationApi : IAsyncDisposable
{
    public const string StartRoute = "/api/v1/registration/start";
    public const string VerifyRoute = "/api/v1/registration/verify-otp";
    public const string ResendRoute = "/api/v1/registration/resend-otp";

    private readonly NpgsqlDataSource database = NpgsqlDataSource.Create(
        Environment.GetEnvironmentVariable("WECAN_TEST_WRITER")!);

    public RegistrationApi(System.Net.IPAddress? clientAddress = null, params (string Key, string Value)[] settings)
        : this(clientAddress, services: null, settings)
    {
    }

    /// <summary>A host with extra test services, such as a fake identity provider, registered last.</summary>
    public RegistrationApi(System.Net.IPAddress? clientAddress, Action<IServiceCollection>? services,
        (string Key, string Value)[] settings)
    {
        Root = ApiPolicyTests.CreateHost(clientAddress);
        foreach (var (key, value) in settings)
        {
            Root = Root.WithWebHostBuilder(builder => builder.UseSetting(key, value));
        }

        Host = Root.WithWebHostBuilder(builder => builder.ConfigureTestServices(collection =>
        {
            Register(collection);
            services?.Invoke(collection);
        }));
    }

    private void Register(IServiceCollection services)
    {
        services.AddSingleton<IVerificationCodeSender>(Sender);
        services.AddSingleton<IWelcomeEmailSender>(Sender);
        services.AddSingleton<INewDeviceEmailSender>(Sender);
        services.AddSingleton<IPasswordResetEmailSender>(Sender);
        services.AddSingleton<ISignInMethodEmailSender>(Sender);
        services.AddSingleton<IAccountDeletionEmailSender>(Sender);
        services.AddSingleton<IAccountDeactivationEmailSender>(Sender);
        services.AddSingleton<IStaffInvitationEmailSender>(Sender);
        services.AddSingleton<IModerationEmailSender>(Sender);
        services.AddSingleton<IStaffAlertEmailSender>(Sender);
        services.AddSingleton<IPhoneCodeSender>(PhoneSender);
        services.AddSingleton(new PhoneDeliverySettings(true, PhoneBudget));
        services.AddSingleton<TimeProvider>(Clock);
    }

    /// <summary>The daily WhatsApp cap on the test host, high enough that only budget tests reach it.</summary>
    public const int PhoneBudget = 100_000;

    public RecordingSender Sender { get; } = new();
    public RecordingPhoneSender PhoneSender { get; } = new();
    public ManualClock Clock { get; } = new(new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));

    /// <summary>The host as configured for production, with the default sender that never delivers.</summary>
    public WebApplicationFactory<Program> Root { get; }

    public WebApplicationFactory<Program> Host { get; }

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await Root.DisposeAsync();
        await database.DisposeAsync();
    }

    internal sealed class RecordingSender
        : IVerificationCodeSender, IWelcomeEmailSender, INewDeviceEmailSender, IPasswordResetEmailSender,
            ISignInMethodEmailSender, IAccountDeletionEmailSender, IAccountDeactivationEmailSender,
            IStaffInvitationEmailSender, IModerationEmailSender, IStaffAlertEmailSender
    {
        public ConcurrentQueue<(string Email, Uri Link)> StaffInvitations { get; } = new();

        public ConcurrentQueue<(string Email, ModerationNotice Notice)> ModerationNotices { get; } = new();

        public ConcurrentQueue<(string Email, StaffAlert Alert)> StaffAlerts { get; } = new();

        public Task<bool> SendStaffAlertAsync(string email, StaffAlert alert, CancellationToken cancellationToken)
        {
            if (Available)
            {
                StaffAlerts.Enqueue((email, alert));
            }

            return Task.FromResult(Available);
        }

        public Task<bool> SendModerationNoticeAsync(string email, ModerationNotice notice,
            CancellationToken cancellationToken)
        {
            ModerationNotices.Enqueue((email, notice));
            return Task.FromResult(Available);
        }

        public Task<bool> SendStaffInvitationAsync(string email, Uri link, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Assert.Equal(TimeSpan.FromHours(48), expiresIn);
            StaffInvitations.Enqueue((email, link));
            return Task.FromResult(Available);
        }

        public ConcurrentQueue<(string Email, DeactivationNotice Notice)> DeactivationNotices { get; } = new();

        public Task<bool> SendDeactivationNoticeAsync(string email, DeactivationNotice notice,
            DateTimeOffset changedAt, CancellationToken cancellationToken)
        {
            DeactivationNotices.Enqueue((email, notice));
            return Task.FromResult(Available);
        }

        public ConcurrentQueue<(string Email, DeletionNotice Notice, DateTimeOffset DeletesAt)> DeletionNotices { get; } =
            new();

        public Task<bool> SendDeletionNoticeAsync(string email, DeletionNotice notice, DateTimeOffset deletesAt,
            CancellationToken cancellationToken)
        {
            DeletionNotices.Enqueue((email, notice, deletesAt));
            return Task.FromResult(Available);
        }

        public ConcurrentQueue<(string Email, string Provider, bool Linked)> SignInMethodChanges { get; } = new();

        public Task<bool> SendSignInMethodChangedAsync(string email, string providerName, bool linked,
            DateTimeOffset changedAt, CancellationToken cancellationToken)
        {
            SignInMethodChanges.Enqueue((email, providerName, linked));
            return Task.FromResult(Available);
        }

        public ConcurrentQueue<(string Email, string Code)> ResetCodes { get; } = new();

        public ConcurrentQueue<(string Email, DateTimeOffset At)> PasswordChanged { get; } = new();

        public ConcurrentQueue<(string Email, string Device, DateTimeOffset At)> NewDevices { get; } = new();

        public ConcurrentQueue<(string Email, string Code)> Sent { get; } = new();
        public ConcurrentQueue<(string Email, string Username)> Welcomed { get; } = new();
        public bool Available { get; set; } = true;

        public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Assert.Equal(TimeSpan.FromMinutes(5), expiresIn);
            if (Available)
            {
                Sent.Enqueue((email, code));
            }

            return Task.FromResult(Available);
        }

        public Task<bool> SendWelcomeAsync(string email, string username, CancellationToken cancellationToken)
        {
            Welcomed.Enqueue((email, username));
            return Task.FromResult(Available);
        }

        public Task<bool> SendNewDeviceAsync(string email, string deviceLabel, DateTimeOffset signedInAt,
            CancellationToken cancellationToken)
        {
            NewDevices.Enqueue((email, deviceLabel, signedInAt));
            return Task.FromResult(Available);
        }

        public Task<bool> SendPasswordResetCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Assert.Equal(TimeSpan.FromMinutes(10), expiresIn);
            if (Available)
            {
                ResetCodes.Enqueue((email, code));
            }

            return Task.FromResult(Available);
        }

        public Task<bool> SendPasswordChangedAsync(string email, DateTimeOffset changedAt,
            CancellationToken cancellationToken)
        {
            PasswordChanged.Enqueue((email, changedAt));
            return Task.FromResult(Available);
        }

        public ConcurrentQueue<(string Email, DateTimeOffset AddedAt)> PasswordAdded { get; } = new();

        public Task<bool> SendPasswordAddedAsync(string email, DateTimeOffset addedAt,
            CancellationToken cancellationToken)
        {
            PasswordAdded.Enqueue((email, addedAt));
            return Task.FromResult(Available);
        }

        /// <summary>The code most recently sent to an address, compared without case.</summary>
        public string LastCodeFor(string email) => Sent.Last(sent =>
            string.Equals(sent.Email, email, StringComparison.OrdinalIgnoreCase)).Code;
    }

    internal sealed class RecordingPhoneSender : IPhoneCodeSender
    {
        public ConcurrentQueue<(string Number, string Code)> Sent { get; } = new();
        public bool Available { get; set; } = true;

        public Task<bool> SendVerificationCodeAsync(string phoneNumber, string code,
            CancellationToken cancellationToken)
        {
            if (Available)
            {
                Sent.Enqueue((phoneNumber, code));
            }

            return Task.FromResult(Available);
        }

        /// <summary>The code most recently sent to an E.164 number.</summary>
        public string LastCodeFor(string number) => Sent.Last(sent => sent.Number == number).Code;
    }

    internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset now = start;
        public void Advance(TimeSpan by) => now += by;

        /// <summary>
        /// Moves to the real time, for a test in which the database or a library also compares with its own clock.
        /// </summary>
        public void FollowRealTime() => now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => now.UtcTicks;
    }

    public static string NewAddress(string prefix = "Person") => $"{prefix}.{Guid.NewGuid():N}@Example.COM";

    /// <summary>A fresh Nepal mobile number in E.164 form, inside a range numbering plans treat as mobile.</summary>
    public static string NewPhone() =>
        "+977984" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 10_000_000)
            .ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string route, string json,
        string? idempotencyKey = null, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await client.SendAsync(request, cancellationToken);
    }

    public static Task<HttpResponseMessage> StartAsync(HttpClient client, string email, string? idempotencyKey = null,
        CancellationToken cancellationToken = default) =>
        PostAsync(client, StartRoute, new JsonObject { ["method"] = "email", ["email"] = email }.ToJsonString(),
            idempotencyKey, cancellationToken);

    public static Task<HttpResponseMessage> StartPhoneAsync(HttpClient client, string phoneNumber,
        string? idempotencyKey = null) =>
        PostAsync(client, StartRoute,
            new JsonObject { ["method"] = "phone", ["phoneNumber"] = phoneNumber }.ToJsonString(), idempotencyKey);

    public static Task<HttpResponseMessage> VerifyAsync(HttpClient client, Guid registrationId, string otp) =>
        PostAsync(client, VerifyRoute,
            new JsonObject { ["registrationId"] = registrationId, ["otp"] = otp }.ToJsonString());

    public static Task<HttpResponseMessage> ResendAsync(HttpClient client, Guid registrationId,
        string? idempotencyKey = null) =>
        PostAsync(client, ResendRoute, new JsonObject { ["registrationId"] = registrationId }.ToJsonString(),
            idempotencyKey);

    /// <summary>Starts registration and returns the attempt reference and the code that was sent.</summary>
    public async Task<(Guid RegistrationId, string Code)> StartedAsync(HttpClient client, string email)
    {
        using var response = await StartAsync(client, email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await ReadObjectAsync(response);
        return (Guid.Parse(body["registrationId"]!.GetValue<string>()), Sender.LastCodeFor(email));
    }

    public static async Task<JsonObject> ReadObjectAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();

    public async Task<long> CountAsync(string sql, params object[] values)
    {
        await using var command = database.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return (long)(await command.ExecuteScalarAsync())!;
    }

    public async Task<T> ScalarAsync<T>(string sql, params object[] values)
    {
        await using var command = database.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task ExecuteAsync(string sql, params object[] values)
    {
        await using var command = database.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        await command.ExecuteNonQueryAsync();
    }

    public static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal(code, problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["traceId"]);
        Assert.Null(problem["errors"]);
    }
}
