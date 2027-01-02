using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using WeCan.Application.Failures;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Bands.Readings;
using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Features.Events.Updates;
using WeCan.Application.Features.Live;
using WeCan.Application.Features.Login.AddPassword;
using WeCan.Application.Features.Login.Cleanup;
using WeCan.Application.Features.Login.CompletePasswordReset;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Login.StartPasswordReset;
using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.ActionRecord;
using WeCan.Application.Features.Moderation.FeatureSwitches;
using WeCan.Application.Features.Moderation.Appeals;
using WeCan.Application.Features.Moderation.BanRecords;
using WeCan.Application.Features.Moderation.BannedWords;
using WeCan.Application.Features.Moderation.ContentChecks;
using WeCan.Application.Features.Moderation.Notices;
using WeCan.Application.Features.Moderation.OwnerlessCommunities;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Application.Features.Moderation.WaitingList;
using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Features.Notifications.QuietTimes;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.People.PersonChoices;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Features.Places.RefreshPlaces;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.AuthenticateRegistration;
using WeCan.Application.Features.Registration.Cleanup;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Registration.GetRegistrationProgress;
using WeCan.Application.Features.Registration.RedeemRegistrationHandoff;
using WeCan.Application.Features.Registration.RequestSignUpReview;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Application.Features.Registration.SaveRegistrationConsents;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Safety.Reports;
using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AccountNames;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Application.Features.Users.AppleNotifications;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.RateLimiting;
using WeCan.Infrastructure.Failures;
using WeCan.Infrastructure.Features.Activities.Activities;
using WeCan.Infrastructure.Features.Activities.Members;
using WeCan.Infrastructure.Features.Bands;
using WeCan.Infrastructure.Features.Chat.Conversations;
using WeCan.Infrastructure.Features.Communities.Communities;
using WeCan.Infrastructure.Features.Communities.Members;
using WeCan.Infrastructure.Features.Communities.Posts;
using WeCan.Infrastructure.Features.Connections.Connections;
using WeCan.Infrastructure.Features.Discovery.SavedItems;
using WeCan.Infrastructure.Features.Discovery.Switches;
using WeCan.Infrastructure.Features.Events.Events;
using WeCan.Infrastructure.Features.Events.Registrations;
using WeCan.Infrastructure.Features.Events.Updates;
using WeCan.Infrastructure.Features.Live;
using WeCan.Infrastructure.Features.Login.AddPassword;
using WeCan.Infrastructure.Features.Login.ExternalSignIn;
using WeCan.Infrastructure.Features.Login.PasswordReset;
using WeCan.Infrastructure.Features.Login.Sessions;
using WeCan.Infrastructure.Features.Login.SignIn;
using WeCan.Infrastructure.Features.Login.SignInMethods;
using WeCan.Infrastructure.Features.Media.Covers;
using WeCan.Infrastructure.Features.Media.Images;
using WeCan.Infrastructure.Features.Media.ProfilePhotos;
using WeCan.Infrastructure.Features.Media.Storage;
using WeCan.Infrastructure.Features.Moderation.Accounts;
using WeCan.Infrastructure.Features.Moderation.ActionRecord;
using WeCan.Infrastructure.Features.Moderation.FeatureSwitches;
using WeCan.Infrastructure.Features.Moderation.Appeals;
using WeCan.Infrastructure.Features.Moderation.BanRecords;
using WeCan.Infrastructure.Features.Moderation.BannedWords;
using WeCan.Infrastructure.Features.Moderation.ContentChecks;
using WeCan.Infrastructure.Features.Moderation.Notices;
using WeCan.Infrastructure.Features.Moderation.OwnerlessCommunities;
using WeCan.Infrastructure.Features.Moderation.Photos;
using WeCan.Infrastructure.Features.Moderation.Places;
using WeCan.Infrastructure.Features.Moderation.ReportCases;
using WeCan.Infrastructure.Features.Moderation.StaffAlerts;
using WeCan.Infrastructure.Features.Moderation.WaitingList;
using WeCan.Infrastructure.Features.Notifications.NotificationList;
using WeCan.Infrastructure.Features.Notifications.PhoneAlerts;
using WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;
using WeCan.Infrastructure.Features.Notifications.Phones;
using WeCan.Infrastructure.Features.Notifications.QuietTimes;
using WeCan.Infrastructure.Features.Now.Invitations;
using WeCan.Infrastructure.Features.Now.Sessions;
using WeCan.Infrastructure.Features.People.PersonChoices;
using WeCan.Infrastructure.Features.People.VisiblePeople;
using WeCan.Infrastructure.Features.Opportunities;
using WeCan.Infrastructure.Features.Opportunities.Applications;
using WeCan.Infrastructure.Features.Places;
using WeCan.Infrastructure.Features.Places.OpenStreetMap;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Profiles.DiscoveryProfiles;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Registration.Cleanup;
using WeCan.Infrastructure.Features.Registration.CompleteRegistration;
using WeCan.Infrastructure.Features.Registration.Delivery;
using WeCan.Infrastructure.Features.Registration.RedeemRegistrationHandoff;
using WeCan.Infrastructure.Features.Registration.RequestSignUpReview;
using WeCan.Infrastructure.Features.Registration.ResendRegistrationOtp;
using WeCan.Infrastructure.Features.Registration.SaveRegistrationConsents;
using WeCan.Infrastructure.Features.Registration.StartRegistration;
using WeCan.Infrastructure.Features.Registration.VerifyRegistrationOtp;
using WeCan.Infrastructure.Features.Safety.Blocks;
using WeCan.Infrastructure.Features.Safety.PublicText;
using WeCan.Infrastructure.Features.Safety.Reports;
using WeCan.Infrastructure.Features.Staff;
using WeCan.Infrastructure.Features.Staff.Accounts;
using WeCan.Infrastructure.Features.Staff.Invitations;
using WeCan.Infrastructure.Features.Staff.Sessions;
using WeCan.Infrastructure.Features.Users.AccountDeactivation;
using WeCan.Infrastructure.Features.Users.AccountDeletion;
using WeCan.Infrastructure.Features.Users.AccountNames;
using WeCan.Infrastructure.Features.Users.AccountPage;
using WeCan.Infrastructure.Features.Users.AppleNotifications;
using WeCan.Infrastructure.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Identity;
using WeCan.Infrastructure.Identity.Tokens;
using WeCan.Infrastructure.RateLimiting;

namespace WeCan.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// The authentication scheme that validates WeCan access tokens when the token server is on. The API sends only
    /// tokens from the WeCan issuer to it; tokens from an external provider keep the JWT bearer scheme.
    /// </summary>
    public const string AccountTokenScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;

    internal const string RegistrationDatabase = "registration";
    internal const string AccountsDatabase = "accounts";
    internal const string CleanupDatabase = "cleanup";
    internal const string LimitsDatabase = "limits";
    internal const string SignInDatabase = "sign-in";
    internal const string SessionsDatabase = "sessions";
    internal const string PasswordResetDatabase = "password-reset";
    internal const string ExternalSignInDatabase = "external-sign-in";
    internal const string ProviderLinksDatabase = "provider-links";
    internal const string AccountDeletionDatabase = "account-deletion";
    internal const string AccountNamesDatabase = "account-names";
    internal const string DiscoveryProfileDatabase = "discovery-profile";
    internal const string SafetyDatabase = "safety";
    internal const string DiscoveryDatabase = "discovery";
    internal const string ConnectionsDatabase = "connections";
    internal const string NotificationsDatabase = "notifications";
    internal const string ChatDatabase = "chat";
    internal const string StaffDatabase = "staff";
    internal const string ModerationDatabase = "moderation";
    internal const string PhotoDatabase = "photos";
    internal const string PeopleDatabase = "people";
    internal const string NowDatabase = "now";
    internal const string ActivitiesDatabase = "activities";
    internal const string CommunitiesDatabase = "communities";

    /// <summary>The key of the data source of Events.</summary>
    internal const string EventsDatabase = "events";

    /// <summary>The key of the data source of Places.</summary>
    internal const string PlacesDatabase = "places";

    /// <summary>The key of the data source of Opportunities.</summary>
    internal const string OpportunitiesDatabase = "opportunities";

    /// <summary>The key of the data source of fitness bands.</summary>
    internal const string BandDatabase = "band";

    /// <summary>The path, relative to the issuer, that Google returns the person to after sign-in.</summary>
    public const string GoogleCallbackPath = "connect/callback/google";

    /// <summary>The provider name the Google registration uses, and the name stored in account links.</summary>
    public const string GoogleProviderName = "Google";

    /// <summary>The path, relative to the issuer, that Apple posts the person's answer to after sign-in.</summary>
    public const string AppleCallbackPath = "connect/callback/apple";

    /// <summary>The provider name the Apple registration uses, and the name stored in account links.</summary>
    public const string AppleProviderName = "Apple";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString,
        string? passwordBlocklistPath = null)
    {
        var options = SecureConnectionString(connectionString);
        services.AddSingleton(_ => NpgsqlDataSource.Create(options));
        services.AddDbContext<AccountStore>((provider, builder) => builder
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            // The API's exception handler logs each failure once, without its message. These events would log the
            // same failure again with its message, and also fire for failures that are handled, such as a taken
            // username, so they are kept at Debug.
            .ConfigureWarnings(warnings => warnings.Log(
                (RelationalEventId.CommandError, LogLevel.Debug),
                (RelationalEventId.ConnectionError, LogLevel.Debug),
                (RelationalEventId.TransactionError, LogLevel.Debug),
                (CoreEventId.SaveChangesFailed, LogLevel.Debug),
                (CoreEventId.QueryIterationFailed, LogLevel.Debug),
                (CoreEventId.OptimisticConcurrencyException, LogLevel.Debug))));
        services.AddSingleton<IFailureClassifier, PostgresFailureClassifier>();
        services.AddScoped<IUserValidator<Account>, AccountValidator>();
        services.AddIdentityCore<Account>(identity =>
        {
            identity.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789._";
            identity.Password.RequiredLength = 15;
            identity.Password.RequireDigit = false;
            identity.Password.RequireLowercase = false;
            identity.Password.RequireUppercase = false;
            identity.Password.RequireNonAlphanumeric = false;
        }).AddPasswordValidator<PasswordLengthValidator>()
            .AddEntityFrameworkStores<AccountStore>();
        services.AddSingleton<IPasswordValidator<Account>>(new PasswordBlocklist(passwordBlocklistPath));
        return services.AddScoped<IUserReader, PostgresUserReader>();
    }

    /// <summary>
    /// Registers the registration stores with their own database role, limited to drafts, challenges, sends,
    /// registration tokens and idempotency records, plus email and username availability checks.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the registration database role.</param>
    /// <param name="verificationKey">Base64 key of at least 32 bytes for keyed verifiers.</param>
    /// <param name="resendApiKey">Resend API key. When absent, no email is sent and delivery reports unavailable.</param>
    /// <param name="resendFrom">Sender address for Resend. Required when an API key is set.</param>
    public static IServiceCollection AddRegistration(this IServiceCollection services, string connectionString,
        string? verificationKey, string? resendApiKey = null, string? resendFrom = null)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(RegistrationDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton(new VerificationKey(verificationKey));
        services.AddSingleton<IVerificationHasher, HmacVerificationHasher>();
        // Names are checked at registration, which also runs without Discovery. AddSafety replaces it with the same
        // filter on its own role.
        services.AddSingleton<IPublicTextFilter>(provider => new PostgresPublicTextFilter(
            provider.GetRequiredKeyedService<NpgsqlDataSource>(RegistrationDatabase),
            provider.GetRequiredService<TimeProvider>()));
        if (string.IsNullOrWhiteSpace(resendApiKey))
        {
            services.AddSingleton<UnavailableVerificationCodeSender>();
            services.AddSingleton<IVerificationCodeSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IWelcomeEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<INewDeviceEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IPasswordResetEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<ISignInMethodEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IAccountDeletionEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IAccountDeactivationEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IStaffInvitationEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IModerationEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IStaffAlertEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
        }
        else
        {
            if (string.IsNullOrWhiteSpace(resendFrom))
            {
                throw new InvalidOperationException("Configure Resend:From when Resend:ApiKey is set.");
            }

            services.AddSingleton(new ResendOptions(resendApiKey, resendFrom));
            services.AddSingleton(provider => new ResendVerificationCodeSender(
                new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
                provider.GetRequiredService<ResendOptions>(),
                provider.GetRequiredService<ILogger<ResendVerificationCodeSender>>()));
            services.AddSingleton<IVerificationCodeSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IWelcomeEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<INewDeviceEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IPasswordResetEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<ISignInMethodEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IAccountDeletionEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IAccountDeactivationEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IStaffInvitationEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IModerationEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IStaffAlertEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
        }

        services.AddScoped<IRegistrationTokens, PostgresRegistrationTokens>();
        services.AddScoped<IRegistrationConsents, PostgresRegistrationConsents>();
        services.AddScoped<IRegistrationProfiles, PostgresRegistrationProfiles>();
        services.AddScoped<IRegistrationProgressReader, PostgresRegistrationProfiles>();
        services.AddScoped<IRegistrationIdempotency, PostgresRegistrationIdempotency>();
        services.AddScoped<IRegistrationResends, PostgresRegistrationResends>();
        services.AddScoped<IRegistrationVerifications, PostgresRegistrationVerifications>();
        return services.AddScoped<IRegistrationDrafts, PostgresRegistrationDrafts>();
    }

    /// <summary>
    /// Registers registration completion with its own database role, the only role that may create accounts. It may
    /// read and remove finished drafts and insert accounts, profiles and consent history.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the account-creation database role.</param>
    public static IServiceCollection AddAccountCreation(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(AccountsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<ISignUpReviews, PostgresSignUpReviews>();
        return services.AddScoped<IRegistrationCompletions, PostgresRegistrationCompletions>();
    }

    /// <summary>
    /// Registers how a banned person is recognized after their account was deleted. Required by
    /// <see cref="AddAccountCreation"/> and <see cref="AddAccountDeletion"/>, also when it is off.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="isOn">Whether codes are kept and compared. Off until a lawyer confirmed it.</param>
    /// <param name="key">Base64 key of at least 32 bytes, used for nothing else. Required when it is on.</param>
    /// <param name="keptForMonths">How long codes are kept after the deletion, or null for two years.</param>
    /// <param name="verificationKey">The key of sign-up codes, which must be another one.</param>
    public static IServiceCollection AddBanRecords(this IServiceCollection services, bool isOn, string? key,
        int? keptForMonths, string? verificationKey) =>
        services.AddSingleton(new BanCodes(isOn, key, keptForMonths, verificationKey));

    /// <summary>
    /// Registers phone number parsing and WhatsApp code delivery. Without an access token nothing is sent and phone
    /// delivery reports unavailable. With one, every other WhatsApp setting is checked and a daily message cap is
    /// required, because each code is a paid message.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="accessToken">WhatsApp Cloud API access token, from the environment only.</param>
    /// <param name="phoneNumberId">The id of the sending business phone number.</param>
    /// <param name="templateName">The approved authentication template.</param>
    /// <param name="templateLanguage">The template's language. Defaults to en_US.</param>
    /// <param name="apiVersion">The Graph API version. Defaults to a pinned, tested version.</param>
    /// <param name="dailyMessageLimit">The most WhatsApp messages sent in one budget window, from 1 to 1,000,000.</param>
    /// <remarks>Requires the shared rate limits, which hold the daily count.</remarks>
    public static IServiceCollection AddPhoneDelivery(this IServiceCollection services, string? accessToken,
        string? phoneNumberId = null, string? templateName = null, string? templateLanguage = null,
        string? apiVersion = null, string? dailyMessageLimit = null)
    {
        services.AddSingleton<IPhoneNumberParser, LibPhoneNumberParser>();
        services.AddSingleton<IMessageBudgetAlerts, LoggedMessageBudgetAlerts>();
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            services.AddSingleton(PhoneDeliverySettings.Disabled);
            return services.AddSingleton<IPhoneCodeSender, UnavailablePhoneCodeSender>();
        }

        if (!int.TryParse(dailyMessageLimit, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var limit) || limit is < 1 or > 1_000_000)
        {
            throw new InvalidOperationException(
                "Configure WhatsApp:DailyMessageLimit as a whole number from 1 to 1000000 when WhatsApp:AccessToken is set.");
        }

        services.AddSingleton(new PhoneDeliverySettings(true, limit));
        services.AddSingleton(new WhatsAppOptions(accessToken, phoneNumberId, templateName, templateLanguage, apiVersion));
        return services.AddSingleton<IPhoneCodeSender>(provider => new MetaWhatsAppCodeSender(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
            provider.GetRequiredService<WhatsAppOptions>(),
            provider.GetRequiredService<ILogger<MetaWhatsAppCodeSender>>()));
    }

    /// <summary>
    /// Registers registration cleanup with its own database role, which may only delete expired registration records
    /// and old security events.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the cleanup database role.</param>
    public static IServiceCollection AddRegistrationCleanup(this IServiceCollection services, string connectionString)
    {
        // One pass needs one connection. A small pool keeps the job from competing with requests.
        var options = new NpgsqlConnectionStringBuilder(SecureConnectionString(connectionString)) { MaxPoolSize = 2 };
        services.AddKeyedSingleton(CleanupDatabase, (_, _) => NpgsqlDataSource.Create(options.ConnectionString));
        return services.AddScoped<IRegistrationCleanup, PostgresRegistrationCleanup>();
    }

    /// <summary>
    /// Registers the rate limits shared by all API servers, with their own database role that can only count
    /// requests. Requires the registration services for the keyed verifier.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the limits database role.</param>
    public static IServiceCollection AddSharedRateLimits(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(LimitsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        return services.AddScoped<ISharedRateLimits, PostgresSharedRateLimits>();
    }

    /// <summary>
    /// Registers password sign-in with its own database role, which may read only an account's identifier, verified
    /// email lookup key, password hash and status, and may only add security events. It cannot change accounts.
    /// Requires <see cref="AddInfrastructure"/> for Identity's password hasher.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the sign-in database role.</param>
    public static IServiceCollection AddPasswordSignIn(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(SignInDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IPasswordCredentials, PostgresPasswordCredentials>();
        return services.AddScoped<ILoginEvents, PostgresLoginEvents>();
    }

    /// <summary>
    /// Registers device sessions with their own database role, which admits devices under the five-device limit,
    /// ends, renews and confirms sessions, and reads only the status of accounts and token server authorizations. Also
    /// registers session cleanup on the cleanup role and the new-device notice, whose address is read through the
    /// accounts role. Requires <see cref="AddTokenServer"/>, <see cref="AddRegistrationCleanup"/>,
    /// <see cref="AddAccountCreation"/> and <see cref="AddRegistration"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the sessions database role.</param>
    public static IServiceCollection AddDeviceSessions(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(SessionsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDeviceSessions, PostgresDeviceSessions>();
        services.AddScoped<ISessionConfirmations, PostgresSessionConfirmations>();
        // New-device notices read the confirmed address through the accounts role, which already holds it.
        services.AddScoped<IAccountEmails, PostgresAccountEmails>();
        return services.AddScoped<ISessionCleanup, PostgresSessionCleanup>();
    }

    /// <summary>
    /// Registers the linking and unlinking of Google and Apple identities with their own database role, which may end
    /// link offers, add, list and remove an account's provider links, and read only the status and address of
    /// accounts and the sign-in time of sessions. It cannot read passwords or create accounts. Offers are created by
    /// the external sign-in role, registered in <see cref="AddExternalSignIn"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the provider links database role.</param>
    public static IServiceCollection AddProviderLinks(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(ProviderLinksDatabase, (_, _) => NpgsqlDataSource.Create(options));
        return services.AddScoped<IProviderLinks, PostgresProviderLinks>();
    }

    /// <summary>
    /// Registers account deletion with its own database role, which schedules and cancels deletions, signs out an
    /// account's devices and, once the 30 days have passed, removes the account's personal data and holds its
    /// username. It cannot read password hashes, profiles or consent history, or create accounts or sessions. Requires
    /// <see cref="AddTokenServer"/> for revoking device tokens, <see cref="AddRegistration"/> for the key that
    /// protects stored Apple tokens, and <see cref="AddExternalSignIn"/> for the Apple client. The same role applies
    /// Apple's server-to-server notifications, which sign out an account, remove its Apple link or schedule its
    /// deletion, and deactivates and reactivates accounts.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the account deletion database role.</param>
    public static IServiceCollection AddAccountDeletion(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(AccountDeletionDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.TryAddSingleton<AppleTokenProtector>();
        services.AddScoped<IAccountDeletions, PostgresAccountDeletions>();
        services.AddScoped<IAccountEvents, PostgresAccountEvents>();
        services.AddScoped<IAppleIdentityChanges, PostgresAppleIdentityChanges>();
        services.AddScoped<IAccountDeactivations, PostgresAccountDeactivations>();
        services.AddScoped<IAccountPageVisits, PostgresAccountPageVisits>();
        services.AddScoped<IAppleNotificationReader, OpenIddictAppleNotificationReader>();
        return services.AddScoped<IAppleAccessRevocation, OpenIddictAppleAccessRevocation>();
    }

    /// <summary>
    /// Registers display name and username changes with their own database role, which reads and changes only the two
    /// names of an active account and holds a username given up. It cannot read password hashes, contacts, full names
    /// or birth dates, or create, delete or sign out accounts.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the account names database role.</param>
    public static IServiceCollection AddAccountNames(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(AccountNamesDatabase, (_, _) => NpgsqlDataSource.Create(options));
        return services.AddScoped<IAccountNames, PostgresAccountNames>();
    }

    /// <summary>
    /// Registers Discovery profiles and their choice lists with their own database role, which reads and changes one
    /// person's answers and records their consent to appear. It learns whether an account may use Discovery only as a
    /// yes or no, and cannot read accounts, birth dates, contacts or consent history.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the Discovery profile database role.</param>
    public static IServiceCollection AddDiscoveryProfiles(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(DiscoveryProfileDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryProfiles, PostgresDiscoveryProfiles>();
        return services.AddScoped<IChoiceLists, PostgresChoiceLists>();
    }

    /// <summary>
    /// Registers blocks, reports and the banned-word filter with their own database role, which changes blocks, adds
    /// reports without being able to read them, and reads the banned words.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the Safety database role.</param>
    public static IServiceCollection AddSafety(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(SafetyDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IBlocks, PostgresBlocks>();
        services.AddScoped<IReports, PostgresReports>();
        return services.AddSingleton<IPublicTextFilter, PostgresPublicTextFilter>();
    }

    /// <summary>
    /// Registers what the features of Discovery share: the switches that open each one, and saved items. Their database
    /// role reads the switches without being able to change them.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the shared Discovery database role.</param>
    public static IServiceCollection AddDiscovery(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(DiscoveryDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton<IFeatureSwitches, PostgresFeatureSwitches>();
        services.AddScoped<IDiscoveryAccess, PostgresDiscoveryAccess>();
        return services.AddScoped<ISavedItems, PostgresSavedItems>();
    }

    /// <summary>
    /// Registers connection requests, connections and the choices that lead to them with their own database role, which leaves an event for each
    /// notification but reads none, and learns of a block only that two people may not deal with each other.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the connections database role.</param>
    public static IServiceCollection AddConnections(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(ConnectionsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, ConnectionCleanup>();
        services.AddScoped<IDiscoveryCleanup, PersonChoiceCleanup>();
        services.AddScoped<IPersonChoices, PostgresPersonChoices>();
        return services.AddScoped<IConnections, PostgresConnections>();
    }

    /// <summary>
    /// Registers the list of people and their profiles with their own database role, which only reads and never reaches
    /// a birth date, a full name, a contact or a block.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the people database role.</param>
    public static IServiceCollection AddPeople(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(PeopleDatabase, (_, _) => NpgsqlDataSource.Create(options));
        return services.AddScoped<IVisiblePeople, PostgresVisiblePeople>();
    }

    /// <summary>
    /// Registers Activities with their own database role, which keeps activities and their members and reads no contact,
    /// birth date, block or message.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the Activities database role.</param>
    public static IServiceCollection AddActivities(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(ActivitiesDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, ActivityCleanup>();
        services.AddScoped<ISavableItems, SavableActivities>();
        services.AddScoped<IOwnItems, PostgresOwnActivities>();
        services.AddScoped<IPlanTimes, PostgresActivities>();
        services.AddScoped<IActivityMembers, PostgresActivityMembers>();
        return services.AddScoped<IActivities, PostgresActivities>();
    }

    /// <summary>
    /// Registers Communities with their own database role, which keeps communities and their members and reads no
    /// contact, message or report.
    /// </summary>
    /// <param name="services">The services to add to.</param>
    /// <param name="connectionString">Connection string for the Communities database role.</param>
    public static IServiceCollection AddCommunities(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(CommunitiesDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, CommunityCleanup>();
        services.AddScoped<ISavableItems, SavableCommunities>();
        services.AddScoped<IOwnItems, PostgresOwnCommunities>();
        services.AddScoped<ICommunityMembers, PostgresCommunityMembers>();
        services.AddScoped<ICommunityPosts, PostgresCommunityPosts>();
        services.AddScoped<IDiscoveryCleanup, CommunityPostCleanup>();
        return services.AddScoped<ICommunities, PostgresCommunities>();
    }

    /// <summary>
    /// Registers Events with their own database role, which keeps events, registrations and updates and reads no contact,
    /// birth date, block or message.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the Events database role.</param>
    public static IServiceCollection AddEvents(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(EventsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, EventCleanup>();
        services.AddScoped<ISavableItems, SavableEvents>();
        services.AddScoped<IOwnItems, PostgresOwnEvents>();
        services.AddScoped<IPlanTimes, PostgresEvents>();
        services.AddScoped<IEventRegistrations, PostgresEventRegistrations>();
        services.AddScoped<IEventUpdates, PostgresEventUpdates>();
        return services.AddScoped<IEvents, PostgresEvents>();
    }

    /// <summary>
    /// Registers Opportunities with their own database role, which keeps listings and reads no contact, birth date, block
    /// or message.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the Opportunities database role.</param>
    public static IServiceCollection AddOpportunities(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(OpportunitiesDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, OpportunityCleanup>();
        services.AddScoped<ISavableItems, SavableOpportunities>();
        services.AddScoped<IOwnItems, PostgresOwnOpportunities>();
        services.AddScoped<IOwnItems, PostgresOwnApplications>();
        services.AddScoped<IPlanTimes, PostgresOpportunities>();
        services.AddScoped<IOpportunityApplications, PostgresOpportunityApplications>();
        return services.AddScoped<IOpportunities, PostgresOpportunities>();
    }

    /// <summary>
    /// Registers fitness bands with their own database role, which reads no account, contact or birth date.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the band database role.</param>
    public static IServiceCollection AddBands(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(BandDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IBandReadingStore, PostgresBandReadings>();
        return services.AddScoped<IBands, PostgresBands>();
    }

    /// <summary>
    /// Registers Places with their own database role, which reads the listed places and nothing about people, and the
    /// source they come from (decision 0008).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the Places database role.</param>
    /// <param name="sourceAddress">
    /// Where to download the extract of OpenStreetMap, over https. When absent, places are not refreshed.
    /// </param>
    public static IServiceCollection AddPlaces(this IServiceCollection services, string connectionString,
        string? sourceAddress)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(PlacesDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<ISavableItems, SavablePlaces>();
        services.AddScoped<IPlaceRefreshes, PostgresPlaceRefreshes>();
        if (!string.IsNullOrWhiteSpace(sourceAddress))
        {
            if (!Uri.TryCreate(sourceAddress, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps
                || address.UserInfo.Length > 0)
            {
                throw new InvalidOperationException("Configure Places:SourceUrl as an https address without a password.");
            }

            services.AddSingleton(new OsmPlaceSourceOptions(address));
            services.AddSingleton<IPlaceSource>(provider => new OsmPlaceSource(CreatePlaceClient(),
                provider.GetRequiredService<OsmPlaceSourceOptions>()));
        }

        return services.AddScoped<IPlaces, PostgresPlaces>();
    }

    // The server of the extract asks nobody to sign in, but wants to know which program asks.
    private static HttpClient CreatePlaceClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromMinutes(30)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WeCan-Backend/1.0");
        return client;
    }

    /// <summary>
    /// Registers WE CAN NOW with its own database role, which keeps sessions and invitations and reads no contact, birth
    /// date, block or message.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the WE CAN NOW database role.</param>
    public static IServiceCollection AddNow(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(NowDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, NowCleanup>();
        services.AddScoped<INowInvitations, PostgresNowInvitations>();
        return services.AddScoped<INowSessions, PostgresNowSessions>();
    }

    /// <summary>
    /// Registers the notification list with its own database role, which turns the events of every feature into
    /// notifications and reads none of the records they refer to.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the notifications database role.</param>
    public static IServiceCollection AddNotifications(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(NotificationsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IDiscoveryCleanup, NotificationCleanup>();
        services.AddScoped<IDiscoveryCleanup, PhoneCleanup>();
        services.AddScoped<IPhones, PostgresPhones>();
        services.AddScoped<IQuietTimes, PostgresQuietTimes>();
        services.AddScoped<IPhoneAlerts, PostgresPhoneAlerts>();
        return services.AddScoped<INotifications, PostgresNotifications>();
    }

    /// <summary>
    /// Registers the push service that brings alerts to phones. Without a key file nothing is prepared or sent, and
    /// notifications stay in the app.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="credentialsPath">The key file of the Google service account, or nothing.</param>
    public static IServiceCollection AddPhoneAlerts(this IServiceCollection services, string? credentialsPath)
    {
        if (string.IsNullOrWhiteSpace(credentialsPath))
        {
            return services.AddSingleton<IPhoneAlertSender, UnavailablePhoneAlertSender>();
        }

        var settings = FirebaseSettings.Read(credentialsPath);
        return services.AddSingleton<IPhoneAlertSender>(provider =>
        {
            var client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
            var clock = provider.GetRequiredService<TimeProvider>();
            return new FirebaseAlertSender(client, settings,
                new GoogleAccessTokens(client, settings, clock, provider.GetRequiredService<ILogger<GoogleAccessTokens>>()),
                clock, provider.GetRequiredService<ILogger<FirebaseAlertSender>>());
        });
    }

    /// <summary>
    /// Registers text chat and the signals of the live connection with their own database role, which adds and reads
    /// messages but cannot change one, open a chat or add a member.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the chat database role.</param>
    public static IServiceCollection AddChat(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(ChatDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton<ILiveSignals, PostgresLiveSignals>();
        return services.AddScoped<IConversations, PostgresConversations>();
    }

    /// <summary>
    /// Registers staff accounts and staff sign-in with their own database role, which reaches no report, profile or chat.
    /// Requires <see cref="AddRegistration"/> and <see cref="AddInfrastructure"/>, whose Identity rules check a new
    /// password.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the staff database role.</param>
    /// <param name="dashboardUrl">The root address of the dashboard website, which invitation links open.</param>
    /// <param name="development">Whether an address without HTTPS is accepted.</param>
    public static IServiceCollection AddStaff(this IServiceCollection services, string connectionString,
        string? dashboardUrl, bool development)
    {
        var options = SecureConnectionString(connectionString);
        if (!Uri.TryCreate(dashboardUrl, UriKind.Absolute, out var address)
            || !(address.Scheme == Uri.UriSchemeHttps || (development && address.Scheme == Uri.UriSchemeHttp))
            || address.PathAndQuery != "/" || address.Fragment.Length > 0 || address.UserInfo.Length > 0)
        {
            throw new InvalidOperationException(
                "Configure Staff:DashboardUrl with the HTTPS address of the staff dashboard, without a path.");
        }

        services.AddKeyedSingleton(StaffDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton(new StaffDashboard(address));
        services.AddSingleton<AuthenticatorSecretProtector>();
        services.AddScoped<IStaffAccounts, PostgresStaffAccounts>();
        services.AddScoped<IStaffAlerts, PostgresStaffAlerts>();
        services.AddScoped<IStaffInvitations, PostgresStaffInvitations>();
        services.AddScoped<IStaffSessions, PostgresStaffSessions>();
        return services.AddScoped<IDiscoveryCleanup, PostgresStaffCleanup>();
    }

    /// <summary>
    /// Registers a person's own photos with their own database role, the image library that stores them anew, and the
    /// storage of their files.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the photos database role.</param>
    /// <param name="r2">
    /// The settings AccountId, Bucket, AccessKeyId and SecretAccessKey of Cloudflare R2, all or none.
    /// </param>
    /// <param name="folder">A folder that takes the place of Cloudflare during development, or null.</param>
    /// <param name="origin">The address of this API, which the links to a folder start with.</param>
    public static IServiceCollection AddProfilePhotos(this IServiceCollection services, string connectionString,
        IConfiguration r2, string? folder, string? origin)
    {
        ArgumentNullException.ThrowIfNull(r2);
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(PhotoDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IProfilePhotos, PostgresProfilePhotos>();
        services.AddScoped<ICovers, PostgresCovers>();
        services.AddSingleton<IPhotoProcessor, SkiaPhotoProcessor>();
        if (R2Options.Create(r2["AccountId"], r2["Bucket"], r2["AccessKeyId"], r2["SecretAccessKey"]) is { } bucket)
        {
            if (!string.IsNullOrWhiteSpace(folder))
            {
                throw new InvalidOperationException("Configure either R2 or PhotoStorage:Folder, not both.");
            }

            services.AddSingleton(bucket);
            services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(
                new BasicAWSCredentials(bucket.AccessKeyId, bucket.SecretAccessKey),
                R2PhotoStorage.Configuration(bucket)));
            services.AddSingleton<IPhotoStorage, R2PhotoStorage>();
            return services.AddSingleton<IStoredPhotoFiles, NoPhotoStorage>();
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            services.AddSingleton<IPhotoStorage, NoPhotoStorage>();
            return services.AddSingleton<IStoredPhotoFiles, NoPhotoStorage>();
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var address))
        {
            throw new InvalidOperationException("PhotoStorage:Folder needs TokenServer:Issuer for its addresses.");
        }

        services.AddSingleton(provider => new FolderPhotoStorage(Path.GetFullPath(folder), address,
            provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IPhotoStorage>(provider => provider.GetRequiredService<FolderPhotoStorage>());
        return services.AddSingleton<IStoredPhotoFiles>(provider => provider.GetRequiredService<FolderPhotoStorage>());
    }

    /// <summary>
    /// Registers the work of staff with its own database role, which reads reported copies and never a chat. Requires
    /// <see cref="AddRegistration"/>, <see cref="AddNotifications"/> and the token server.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the moderation database role.</param>
    public static IServiceCollection AddModeration(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(ModerationDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IWaitingList, PostgresWaitingList>();
        services.AddScoped<IReportCases, PostgresReportCases>();
        services.AddScoped<IPhotoChecks, PostgresPhotoChecks>();
        services.AddScoped<IContentChecks, PostgresContentChecks>();
        services.AddScoped<IOwnerlessCommunities, PostgresOwnerlessCommunities>();
        services.AddScoped<IPlaceDesk, PostgresPlaceDesk>();
        services.AddScoped<IDiscoveryCleanup, ContentCheckCleanup>();
        services.AddScoped<IAccountReviews, PostgresAccountReviews>();
        services.AddScoped<IAccountRestrictions, PostgresAccountRestrictions>();
        services.AddScoped<IAppeals, PostgresAppeals>();
        services.AddScoped<IDiscoveryCleanup, AppealTextCleanup>();
        services.AddScoped<IBanRecords, PostgresBanRecords>();
        services.AddScoped<IDiscoveryCleanup, BanRecordCleanup>();
        services.AddScoped<IDiscoveryCleanup, OldRecordCleanup>();
        services.AddScoped<IStaffActionRecord, PostgresStaffActionRecord>();
        services.AddScoped<IFeatureSwitchDesk, PostgresFeatureSwitchDesk>();
        services.AddScoped<IBannedWordEditor, PostgresBannedWordEditor>();
        services.AddScoped<IAccountNotices, PostgresAccountNotices>();
        services.AddScoped<IDiscoveryCleanup, RestrictionCleanup>();
        return services.AddScoped<IDiscoveryCleanup, ReportCopyCleanup>();
    }

    /// <summary>
    /// Registers password reset with its own database role, which counts sends and stores codes for a contact,
    /// finds the active account with that confirmed contact, changes only its password columns and ends its reset
    /// tokens, codes and device sessions. The same role adds a first password to a Google or Apple account, which it
    /// can tell has none only through <c>wecan.user_has_password</c>. Requires <see cref="AddTokenServer"/>, <see cref="AddDeviceSessions"/>,
    /// <see cref="AddRegistration"/> and <see cref="AddInfrastructure"/>, whose Identity rules check the new password.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the password reset database role.</param>
    public static IServiceCollection AddPasswordReset(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(PasswordResetDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddScoped<IPasswordResetRequests, PostgresPasswordResetRequests>();
        services.AddScoped<IPasswordResetVerifications, PostgresPasswordResetVerifications>();
        services.AddScoped<IPasswordAdditions, PostgresPasswordAdditions>();
        return services.AddScoped<IPasswordResetCompletions, PostgresPasswordResetCompletions>();
    }

    /// <summary>
    /// Registers the OpenIddict authorization server (decision 0003) when <c>TokenServer:Enabled</c> is true, and
    /// the validation of its access tokens by the API under <see cref="AccountTokenScheme"/>.
    /// </summary>
    /// <remarks>
    /// The server offers only authorization code with PKCE S256 and refresh tokens, to the one public app client.
    /// Access tokens are signed JWTs (type at+jwt) valid for 15 minutes; refresh tokens rotate on every use and
    /// expire after 30 days without use, and never outlive their device session, so 90 days at most. Each code and
    /// refresh is checked against the session first. Authorization codes and refresh tokens are encrypted and
    /// recorded, so they can be revoked and a reused refresh token is detected. Every setting is validated here, so a missing key,
    /// issuer or redirect address stops startup.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The <c>TokenServer</c> configuration section.</param>
    /// <param name="audience">The API audience written into access tokens.</param>
    /// <param name="tokensConnectionString">Connection string for the serving role <c>wecan_tokens</c>.</param>
    /// <param name="clientsConnectionString">
    /// Connection string for <c>wecan_token_clients</c>, used only to register the app client at startup.
    /// </param>
    /// <param name="development">Whether the host runs in Development, which allows a plain-HTTP loopback issuer.</param>
    public static IServiceCollection AddTokenServer(this IServiceCollection services, IConfigurationSection section,
        string? audience, string? tokensConnectionString, string? clientsConnectionString, bool development)
    {
        var settings = TokenServerSettings.Read(section, audience, development);
        if (string.IsNullOrWhiteSpace(tokensConnectionString))
        {
            throw new InvalidOperationException("Configure ConnectionStrings:WeCanTokens.");
        }

        if (string.IsNullOrWhiteSpace(clientsConnectionString))
        {
            throw new InvalidOperationException("Configure ConnectionStrings:WeCanTokenClients.");
        }

        var serving = NpgsqlDataSource.Create(SecureConnectionString(tokensConnectionString));
        // Used once per start, so one connection is enough.
        var clients = new NpgsqlConnectionStringBuilder(SecureConnectionString(clientsConnectionString))
        {
            MaxPoolSize = 1
        };
        var registration = NpgsqlDataSource.Create(clients.ConnectionString);
        services.AddSingleton(settings);
        services.AddSingleton(new TokenDataSources(serving, registration));
        services.AddScoped<TokenDatabase>();
        services.AddDbContext<TokenStore>((provider, builder) => builder
            .UseNpgsql(provider.GetRequiredService<TokenDatabase>().Current)
            .UseOpenIddict<Guid>()
            .ConfigureWarnings(warnings => warnings.Log(
                (RelationalEventId.CommandError, LogLevel.Debug),
                (RelationalEventId.ConnectionError, LogLevel.Debug),
                (RelationalEventId.TransactionError, LogLevel.Debug),
                (CoreEventId.SaveChangesFailed, LogLevel.Debug),
                (CoreEventId.QueryIterationFailed, LogLevel.Debug),
                (CoreEventId.OptimisticConcurrencyException, LogLevel.Debug))));
        services.AddHostedService<TokenClientRegistration>();

        services.AddOpenIddict()
            .AddCore(core => core.UseEntityFrameworkCore().UseDbContext<TokenStore>().ReplaceDefaultEntities<Guid>())
            .AddServer(server =>
            {
                server.SetIssuer(settings.Issuer)
                    .SetAuthorizationEndpointUris("connect/authorize")
                    .SetTokenEndpointUris("connect/token")
                    .AllowAuthorizationCodeFlow()
                    .AllowRefreshTokenFlow()
                    .RequireProofKeyForCodeExchange()
                    // OpenIddict also offers the plain method by default, where the challenge is the secret itself.
                    .Configure(options =>
                    {
                        options.CodeChallengeMethods.Clear();
                        options.CodeChallengeMethods.Add(OpenIddictConstants.CodeChallengeMethods.Sha256);
                    })
                    .RegisterScopes(OpenIddictConstants.Scopes.OfflineAccess, TokenServerSettings.ProfileReadScope,
                        TokenServerSettings.ManageSessionsScope, TokenServerSettings.ManageSignInMethodsScope,
                        TokenServerSettings.DeleteAccountScope, TokenServerSettings.DeactivateAccountScope,
                        TokenServerSettings.EditProfileScope, TokenServerSettings.UseDiscoveryScope,
                        TokenServerSettings.UseChatScope, TokenServerSettings.UseBandScope)
                    .SetAccessTokenLifetime(TimeSpan.FromMinutes(15))
                    .SetRefreshTokenLifetime(TimeSpan.FromDays(30))
                    // A used refresh token still works for 30 seconds, so a response lost on a mobile network does
                    // not sign the device out. After that, using it again ends the whole sign-in.
                    .SetRefreshTokenReuseLeeway(TimeSpan.FromSeconds(30))
                    .SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(2))
                    // Access tokens are read by the API itself, so they are signed but not encrypted (decision 0003).
                    .DisableAccessTokenEncryption()
                    .AddSigningKey(settings.SigningKey)
                    .AddEncryptionKey(settings.EncryptionKey)
                    .AddEventHandler(RequireS256CodeChallenge.Descriptor)
                    .AddEventHandler(EnforceDeviceSession.Descriptor);

                // A request that passes every protocol check continues to the API's sign-in page, which issues the
                // code once the password is checked.
                var aspNetCore = server.UseAspNetCore().EnableAuthorizationEndpointPassthrough();
                if (development && settings.Issuer.Scheme == Uri.UriSchemeHttp)
                {
                    aspNetCore.DisableTransportSecurityRequirement();
                }
            })
            // The API validates its own access tokens with the server's keys and issuer, so no discovery request is
            // made. The audience must be the API's, and every accepted token's device session must still be live.
            .AddValidation(validation =>
            {
                validation.UseLocalServer();
                validation.UseAspNetCore();
                validation.AddAudiences(settings.Audience)
                    .AddEventHandler(RequireLiveSession.Descriptor);
            });
        return services;
    }

    /// <summary>
    /// Registers sign-in with Google and Apple and the stores of provider sign-in on their own database role, which reads
    /// account links and verified addresses, starts provider sign-up drafts and issues their registration tokens,
    /// but cannot create accounts or links. Requires <see cref="AddTokenServer"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The OpenIddict client talks to Google on the server, so the client secret never reaches the app. It uses the
    /// authorization code flow with PKCE and a nonce, checks Google's signed identity token against the keys Google
    /// publishes, and protects its state with the token server's keys, so any server behind a load balancer can
    /// finish a sign-in that another started.
    /// </para>
    /// <para>
    /// Google is offered only when both its client identifier and secret are configured, and Apple only when its
    /// services identifier, team identifier, key identifier and private key file are all configured. A provider
    /// without settings has no registration, so no sign-in with it can start.
    /// </para>
    /// <para>
    /// Apple has no fixed client secret. The OpenIddict integration signs a short-lived client assertion with the
    /// Apple private key (ES256) for each code exchange, so the key file never leaves the server.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="google">The <c>Google</c> configuration section, with <c>ClientId</c> and <c>ClientSecret</c>.</param>
    /// <param name="apple">
    /// The <c>Apple</c> configuration section, with <c>ClientId</c> (the services identifier), <c>TeamId</c>,
    /// <c>KeyId</c> and <c>KeyPath</c> (the downloaded <c>.p8</c> file).
    /// </param>
    /// <param name="tokenServer">The <c>TokenServer</c> configuration section.</param>
    /// <param name="audience">The API audience, read with the token server settings.</param>
    /// <param name="connectionString">Connection string for the external sign-in database role.</param>
    /// <param name="development">Whether the host runs in Development, which allows a plain-HTTP loopback issuer.</param>
    public static IServiceCollection AddExternalSignIn(this IServiceCollection services, IConfigurationSection google,
        IConfigurationSection apple, IConfigurationSection tokenServer, string? audience, string connectionString,
        bool development)
    {
        ArgumentNullException.ThrowIfNull(google);
        ArgumentNullException.ThrowIfNull(apple);
        var settings = TokenServerSettings.Read(tokenServer, audience, development);
        var clientId = google["ClientId"];
        var clientSecret = google["ClientSecret"];
        if (string.IsNullOrWhiteSpace(clientId) != string.IsNullOrWhiteSpace(clientSecret))
        {
            // Half a configuration is a mistake, never a choice to turn Google off.
            throw new InvalidOperationException("Configure both Google:ClientId and Google:ClientSecret, or neither.");
        }

        var googleEnabled = !string.IsNullOrWhiteSpace(clientId);
        var appleSettings = AppleSignInSettings.Read(apple);
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(ExternalSignInDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton(new ExternalSignInAvailability(googleEnabled, appleSettings is not null));
        if (appleSettings is not null)
        {
            services.AddSingleton(new AppleNotificationAudiences(appleSettings.NotificationAudiences));
        }

        services.AddScoped<IExternalSignInTickets, PostgresExternalSignInTickets>();
        services.AddScoped<IExternalAccounts, PostgresExternalAccounts>();
        services.AddScoped<IRegistrationHandoffs, PostgresRegistrationHandoffs>();
        services.AddScoped<IProviderLinkOffers, PostgresProviderLinkOffers>();
        services.TryAddSingleton<AppleTokenProtector>();
        services.AddScoped<IAppleRefreshTokens, PostgresAppleRefreshTokens>();

        services.AddOpenIddict().AddClient(client =>
        {
            client.AllowAuthorizationCodeFlow()
                .SetRedirectionEndpointUris(GoogleCallbackPath, AppleCallbackPath)
                .AddSigningKey(settings.SigningKey)
                .AddEncryptionKey(settings.EncryptionKey);

            // The callback continues to the API's own action, which turns the result into a one-time ticket.
            // Errors, such as the person cancelling at Google, reach it too, so the person gets a page to return
            // to the app instead of a bare error.
            var aspNetCore = client.UseAspNetCore()
                .EnableRedirectionEndpointPassthrough()
                .EnableErrorPassthrough()
                // Sign-ins are started only through the OpenIddict scheme, so no scheme per provider is needed.
                .DisableAutomaticAuthenticationSchemeForwarding();
            if (development && settings.Issuer.Scheme == Uri.UriSchemeHttp)
            {
                aspNetCore.DisableTransportSecurityRequirement();
            }

            client.UseSystemNetHttp();
            if (googleEnabled)
            {
                // The maintained Google integration knows Google's issuer quirks and endpoints. Only the address
                // scope is asked for: the person types their own name in the app.
                client.UseWebProviders().AddGoogle(provider => provider
                    .SetClientId(clientId!)
                    .SetClientSecret(clientSecret!)
                    .SetRedirectUri(new Uri(settings.Issuer, GoogleCallbackPath))
                    .SetProviderName(GoogleProviderName)
                    .AddScopes(OpenIddictConstants.Scopes.Email)
                    // Shared phones are common: Google always asks which account to use.
                    .SetPrompt("select_account"));
            }

            if (appleSettings is not null)
            {
                // Apple answers with a form post to the callback. Only the address scope is asked for: the name
                // Apple can share once is not needed, because the person types it in the app.
                client.UseWebProviders().AddApple(provider => provider
                    .SetClientId(appleSettings.ClientId)
                    .SetTeamId(appleSettings.TeamId)
                    .SetSigningKey(appleSettings.SigningKey)
                    .SetRedirectUri(new Uri(settings.Issuer, AppleCallbackPath))
                    .SetProviderName(AppleProviderName)
                    .AddScopes(OpenIddictConstants.Scopes.Email));
            }
        });
        return services;
    }

    private static string SecureConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var options = new NpgsqlConnectionStringBuilder(connectionString);
        if (options.Host?.StartsWith('/') != true)
        {
            options.SslMode = SslMode.VerifyFull;
        }

        options.IncludeErrorDetail = false;
        options.LogParameters = false;
        // Every request reads a page or a row. PostgreSQL guesses the cost of several queries far too high, and
        // would then spend longer on compiling them than on running them.
        options.Options = $"{options.Options} -c jit=off".TrimStart();
        return options.ConnectionString;
    }
}
