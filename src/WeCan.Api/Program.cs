using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using WeCan.Api;
using WeCan.Api.Common;
using WeCan.Api.Features.Bands;
using WeCan.Api.Features.Discovery.CleanUpDiscovery;
using WeCan.Api.Features.Live;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Login.Cleanup;
using WeCan.Api.Features.Login.PasswordReset;
using WeCan.Api.Features.Notifications.DispatchEvents;
using WeCan.Api.Features.Notifications.SendPhoneAlerts;
using WeCan.Api.Features.Moderation.AlertStaff;
using WeCan.Api.Features.Now.KeepNowTime;
using WeCan.Api.Features.Places.RefreshPlaces;
using WeCan.Api.Features.Plans.KeepPlanTime;
using WeCan.Api.Features.Registration;
using WeCan.Api.Features.Registration.Cleanup;
using WeCan.Api.Features.Staff;
using WeCan.Api.Features.Staff.CreateManager;
using WeCan.Api.Features.Users.CompleteAccountDeletions;
using WeCan.Api.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Activities.AcceptActivityMember;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Activities.BrowseActivities;
using WeCan.Application.Features.Activities.CancelActivity;
using WeCan.Application.Features.Activities.CreateActivity;
using WeCan.Application.Features.Activities.DeclineActivityMember;
using WeCan.Application.Features.Activities.GetActivity;
using WeCan.Application.Features.Activities.InviteToActivity;
using WeCan.Application.Features.Activities.JoinActivity;
using WeCan.Application.Features.Activities.LeaveActivity;
using WeCan.Application.Features.Activities.ListActivityMembers;
using WeCan.Application.Features.Activities.PublishActivity;
using WeCan.Application.Features.Activities.RemoveActivityMember;
using WeCan.Application.Features.Activities.UpdateActivity;
using WeCan.Application.Features.Bands.ChangeBandPermission;
using WeCan.Application.Features.Bands.ConnectBand;
using WeCan.Application.Features.Bands.DeleteBandData;
using WeCan.Application.Features.Bands.DisconnectBand;
using WeCan.Application.Features.Bands.GetBand;
using WeCan.Application.Features.Bands.GetBandDay;
using WeCan.Application.Features.Bands.SaveBandReadings;
using WeCan.Application.Features.Chat.DeleteMessage;
using WeCan.Application.Features.Chat.GetConversation;
using WeCan.Application.Features.Chat.LeaveConversation;
using WeCan.Application.Features.Chat.ListConversations;
using WeCan.Application.Features.Chat.MarkConversationRead;
using WeCan.Application.Features.Chat.MuteConversation;
using WeCan.Application.Features.Chat.ReadMessages;
using WeCan.Application.Features.Chat.SendMessage;
using WeCan.Application.Features.Chat.SignalTyping;
using WeCan.Application.Features.Communities.AcceptCommunityMember;
using WeCan.Application.Features.Communities.BrowseCommunities;
using WeCan.Application.Features.Communities.ChangeCommunityRole;
using WeCan.Application.Features.Communities.CloseCommunity;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Communities.CreateCommunity;
using WeCan.Application.Features.Communities.CreateCommunityPost;
using WeCan.Application.Features.Communities.CreateCommunityReply;
using WeCan.Application.Features.Communities.DeclineCommunityMember;
using WeCan.Application.Features.Communities.DeleteCommunityPost;
using WeCan.Application.Features.Communities.DeleteCommunityReply;
using WeCan.Application.Features.Communities.GetCommunity;
using WeCan.Application.Features.Communities.GetCommunityPost;
using WeCan.Application.Features.Communities.InviteToCommunity;
using WeCan.Application.Features.Communities.JoinCommunity;
using WeCan.Application.Features.Communities.LeaveCommunity;
using WeCan.Application.Features.Communities.ListCommunityMembers;
using WeCan.Application.Features.Communities.ListCommunityPosts;
using WeCan.Application.Features.Communities.ListCommunityReplies;
using WeCan.Application.Features.Communities.MarkCommunityRead;
using WeCan.Application.Features.Communities.RemoveCommunityCover;
using WeCan.Application.Features.Communities.RemoveCommunityMember;
using WeCan.Application.Features.Communities.SetCommunityCover;
using WeCan.Application.Features.Communities.SubmitCommunity;
using WeCan.Application.Features.Communities.TransferCommunity;
using WeCan.Application.Features.Communities.UpdateCommunity;
using WeCan.Application.Features.Connections.AcceptConnectionRequest;
using WeCan.Application.Features.Connections.CancelConnectionRequest;
using WeCan.Application.Features.Connections.DeclineConnectionRequest;
using WeCan.Application.Features.Connections.ListConnectionRequests;
using WeCan.Application.Features.Connections.ListConnections;
using WeCan.Application.Features.Connections.RemoveConnection;
using WeCan.Application.Features.Connections.SendConnectionRequest;
using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Application.Features.Discovery.Cards;
using WeCan.Application.Features.Discovery.GetDiscoveryHome;
using WeCan.Application.Features.Discovery.GetPlanAllowance;
using WeCan.Application.Features.Discovery.ListDiscoveryFeatures;
using WeCan.Application.Features.Discovery.ListOwnItems;
using WeCan.Application.Features.Discovery.SearchDiscovery;
using WeCan.Application.Features.Discovery.ListSavedItems;
using WeCan.Application.Features.Discovery.RemoveSavedItem;
using WeCan.Application.Features.Discovery.SaveItem;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.BrowseEvents;
using WeCan.Application.Features.Events.CancelEvent;
using WeCan.Application.Features.Events.CreateEvent;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Events.GetEvent;
using WeCan.Application.Features.Events.ListEventRegistrations;
using WeCan.Application.Features.Events.ListEventUpdates;
using WeCan.Application.Features.Events.PublishEvent;
using WeCan.Application.Features.Events.RegisterForEvent;
using WeCan.Application.Features.Events.RemoveEventCover;
using WeCan.Application.Features.Events.RemoveEventRegistration;
using WeCan.Application.Features.Events.SendEventUpdate;
using WeCan.Application.Features.Events.SetEventCover;
using WeCan.Application.Features.Events.UnregisterFromEvent;
using WeCan.Application.Features.Events.UpdateEvent;
using WeCan.Application.Features.Login.AddPassword;
using WeCan.Application.Features.Login.CheckSession;
using WeCan.Application.Features.Login.CompleteAppleSignIn;
using WeCan.Application.Features.Login.CompleteGoogleSignIn;
using WeCan.Application.Features.Login.CompletePasswordReset;
using WeCan.Application.Features.Login.CompleteSessionConfirmation;
using WeCan.Application.Features.Login.ConfirmSession;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.GetSignInPage;
using WeCan.Application.Features.Login.ListSessions;
using WeCan.Application.Features.Login.ListSignInMethods;
using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.RenewSession;
using WeCan.Application.Features.Login.ReplaceDevice;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Login.SignOutCurrentSession;
using WeCan.Application.Features.Login.SignOutOtherSessions;
using WeCan.Application.Features.Login.SignOutSession;
using WeCan.Application.Features.Login.StartPasswordReset;
using WeCan.Application.Features.Login.StartSessionConfirmation;
using WeCan.Application.Features.Login.UnlinkSignInMethod;
using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Media.AddProfilePhoto;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.ListProfilePhotos;
using WeCan.Application.Features.Media.OpenStoredPhoto;
using WeCan.Application.Features.Media.OrderProfilePhotos;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.RemoveProfilePhoto;
using WeCan.Application.Features.Media.Uploads;
using WeCan.Application.Features.Moderation.AddBannedWord;
using WeCan.Application.Features.Moderation.AddPlace;
using WeCan.Application.Features.Moderation.ApproveContent;
using WeCan.Application.Features.Moderation.ApprovePhoto;
using WeCan.Application.Features.Moderation.BanAccount;
using WeCan.Application.Features.Moderation.CheckPlace;
using WeCan.Application.Features.Moderation.CorrectPlace;
using WeCan.Application.Features.Moderation.DecideAppeal;
using WeCan.Application.Features.Moderation.DecideSignUpReview;
using WeCan.Application.Features.Moderation.DismissReportCase;
using WeCan.Application.Features.Moderation.FindAccount;
using WeCan.Application.Features.Moderation.GetAccountNotice;
using WeCan.Application.Features.Moderation.GetAppeal;
using WeCan.Application.Features.Moderation.GetContentCheck;
using WeCan.Application.Features.Moderation.GetOwnerlessCommunity;
using WeCan.Application.Features.Moderation.GetPhotoCheck;
using WeCan.Application.Features.Moderation.GetReportCase;
using WeCan.Application.Features.Moderation.GetSignUpReview;
using WeCan.Application.Features.Moderation.GetStaffPlace;
using WeCan.Application.Features.Moderation.HidePlace;
using WeCan.Application.Features.Moderation.LiftAccountRestriction;
using WeCan.Application.Features.Moderation.ListBannedWords;
using WeCan.Application.Features.Moderation.ListFeatureSwitches;
using WeCan.Application.Features.Moderation.ListPlace;
using WeCan.Application.Features.Moderation.ListReviewQueue;
using WeCan.Application.Features.Moderation.ListStaffActions;
using WeCan.Application.Features.Moderation.ListStaffPlaces;
using WeCan.Application.Features.Moderation.NameCommunityOwner;
using WeCan.Application.Features.Moderation.RefuseContent;
using WeCan.Application.Features.Moderation.RefusePhoto;
using WeCan.Application.Features.Moderation.RemoveBannedWord;
using WeCan.Application.Features.Moderation.RemovePhoto;
using WeCan.Application.Features.Moderation.RemovePlaceCover;
using WeCan.Application.Features.Moderation.RemoveReportedContent;
using WeCan.Application.Features.Moderation.RequireNewName;
using WeCan.Application.Features.Moderation.ReviewAccount;
using WeCan.Application.Features.Moderation.SetFeatureSwitch;
using WeCan.Application.Features.Moderation.SetPlaceCover;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Application.Features.Moderation.SuspendAccount;
using WeCan.Application.Features.Moderation.WarnAccount;
using WeCan.Application.Features.Notifications.DispatchEvents;
using WeCan.Application.Features.Notifications.GetNotificationSettings;
using WeCan.Application.Features.Notifications.GetQuietHours;
using WeCan.Application.Features.Notifications.ListNotifications;
using WeCan.Application.Features.Notifications.MarkNotificationRead;
using WeCan.Application.Features.Notifications.MarkNotificationsRead;
using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Notifications.RegisterPhone;
using WeCan.Application.Features.Notifications.RemovePhone;
using WeCan.Application.Features.Notifications.SaveNotificationSettings;
using WeCan.Application.Features.Notifications.SaveQuietHours;
using WeCan.Application.Features.Notifications.SendPhoneAlerts;
using WeCan.Application.Features.Now.AcceptNowInvitation;
using WeCan.Application.Features.Now.BrowseNowSessions;
using WeCan.Application.Features.Now.CancelNowInvitation;
using WeCan.Application.Features.Now.DeclineNowInvitation;
using WeCan.Application.Features.Now.EndNowSession;
using WeCan.Application.Features.Now.ExtendNowSession;
using WeCan.Application.Features.Now.GetNowInvitation;
using WeCan.Application.Features.Now.GetNowSession;
using WeCan.Application.Features.Now.GetOwnNow;
using WeCan.Application.Features.Now.KeepNowTime;
using WeCan.Application.Features.Now.ListNowInvitations;
using WeCan.Application.Features.Now.PauseNowSession;
using WeCan.Application.Features.Now.ResumeNowSession;
using WeCan.Application.Features.Now.SendNowInvitation;
using WeCan.Application.Features.Now.StartNowSession;
using WeCan.Application.Features.People.BrowsePeople;
using WeCan.Application.Features.People.BrowsePeopleCards;
using WeCan.Application.Features.People.ChoosePerson;
using WeCan.Application.Features.People.FindPersonByUsername;
using WeCan.Application.Features.People.GetPerson;
using WeCan.Application.Features.People.UndoPersonChoice;
using WeCan.Application.Features.Opportunities.AcceptApplication;
using WeCan.Application.Features.Opportunities.ApplyToOpportunity;
using WeCan.Application.Features.Opportunities.BrowseOpportunities;
using WeCan.Application.Features.Opportunities.CloseOpportunity;
using WeCan.Application.Features.Opportunities.CreateOpportunity;
using WeCan.Application.Features.Opportunities.DeclineApplication;
using WeCan.Application.Features.Opportunities.GetOpportunity;
using WeCan.Application.Features.Opportunities.ListOpportunityApplications;
using WeCan.Application.Features.Opportunities.ListOpportunityCategories;
using WeCan.Application.Features.Opportunities.ListSkills;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Opportunities.PublishOpportunity;
using WeCan.Application.Features.Opportunities.UpdateOpportunity;
using WeCan.Application.Features.Opportunities.WithdrawApplication;
using WeCan.Application.Features.Places.BrowsePlaces;
using WeCan.Application.Features.Places.GetPlace;
using WeCan.Application.Features.Places.ListPlaceCategories;
using WeCan.Application.Features.Places.RefreshPlaces;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Application.Features.Profiles.ChangeDiscoveryVisibility;
using WeCan.Application.Features.Profiles.GetDiscoveryProfile;
using WeCan.Application.Features.Profiles.ListActivityCategories;
using WeCan.Application.Features.Profiles.ListInterests;
using WeCan.Application.Features.Profiles.ListLanguages;
using WeCan.Application.Features.Profiles.SaveDiscoveryProfile;
using WeCan.Application.Features.Profiles.SearchAreas;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.AuthenticateRegistration;
using WeCan.Application.Features.Registration.CheckUsernameAvailability;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Registration.GetRegistrationProgress;
using WeCan.Application.Features.Registration.RedeemRegistrationHandoff;
using WeCan.Application.Features.Registration.RequestSignUpReview;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Application.Features.Registration.SavePersonalDetails;
using WeCan.Application.Features.Registration.SaveRegistrationConsents;
using WeCan.Application.Features.Registration.SaveUsername;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Registration.SuggestUsernames;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using WeCan.Application.Features.Safety.BlockUser;
using WeCan.Application.Features.Safety.ListBlocks;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Safety.ReportContent;
using WeCan.Application.Features.Safety.UnblockUser;
using WeCan.Application.Features.Staff.AcceptStaffInvitation;
using WeCan.Application.Features.Staff.AuthenticateStaff;
using WeCan.Application.Features.Staff.CloseStaffAccount;
using WeCan.Application.Features.Staff.ConfirmStaffIdentity;
using WeCan.Application.Features.Staff.CreateManager;
using WeCan.Application.Features.Staff.GetCurrentStaff;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Staff.InviteStaff;
using WeCan.Application.Features.Staff.ListStaff;
using WeCan.Application.Features.Staff.OpenStaffInvitation;
using WeCan.Application.Features.Staff.ResetStaffSignIn;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.Features.Staff.SignInStaff;
using WeCan.Application.Features.Staff.SignOutStaff;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Application.Features.Users.CancelAccountDeletion;
using WeCan.Application.Features.Users.ChangeDisplayName;
using WeCan.Application.Features.Users.ChangeUsername;
using WeCan.Application.Features.Users.CompleteAccountDeletions;
using WeCan.Application.Features.Users.DeactivateAccount;
using WeCan.Application.Features.Users.DeleteAccountOnPage;
using WeCan.Application.Features.Users.CheckNewUsername;
using WeCan.Application.Features.Users.GetAccountNames;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Users.KeepAccountOnPage;
using WeCan.Application.Features.Users.OpenAccountPage;
using WeCan.Application.Features.Users.ProveAccount;
using WeCan.Application.Features.Users.ReactivateAccount;
using WeCan.Application.Features.Users.ReceiveAppleNotification;
using WeCan.Application.Features.Users.RequestAccountDeletion;
using WeCan.Application.Features.Users.SendAccountCode;
using WeCan.Application.Features.Users.SendAppeal;
using WeCan.Application.Features.Users.VerifyAccountCode;
using WeCan.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
// The web server's own request log writes each address with its query string, which can hold a sign-in state, a
// provider's one-time code or the text of a search. It is held at Warning, whatever the logging configuration says, and
// one line per request with the method, path, status and duration takes its place.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.RequestMethod | HttpLoggingFields.RequestPath
        | HttpLoggingFields.ResponseStatusCode | HttpLoggingFields.Duration;
    options.CombineLogs = true;
});
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
    // Report malformed input without echoing field values or parser messages.
    options.InvalidModelStateResponseFactory = context => new ObjectResult(context.HttpContext.RequestServices
        .GetRequiredService<ProblemDetailsFactory>().CreateProblemDetails(context.HttpContext, StatusCodes.Status400BadRequest))
    {
        StatusCode = StatusCodes.Status400BadRequest,
        ContentTypes = { "application/problem+json" }
    });
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("WeCan")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCan."),
    // Without the list every password check would fail closed, so a missing list stops startup instead.
    builder.Configuration["Identity:PasswordBlocklistPath"] is { Length: > 0 } blocklistPath
        ? blocklistPath
        : throw new InvalidOperationException("Configure Identity:PasswordBlocklistPath."));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentCaller, HttpCurrentCaller>();
builder.Services.AddScoped<ICurrentStaff, HttpCurrentStaff>();
builder.Services.AddScoped<GetCurrentUserHandler>();
builder.Services.AddSingleton(TimeProvider.System);
var resendApiKey = builder.Configuration["Resend:ApiKey"];
if (builder.Environment.IsProduction() && !string.IsNullOrWhiteSpace(resendApiKey))
{
    throw new InvalidOperationException("Resend is for development only. Production email uses Amazon SES.");
}

builder.Services.AddRegistration(builder.Configuration.GetConnectionString("WeCanRegistration")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCanRegistration."),
    builder.Configuration["Registration:VerificationKey"], resendApiKey, builder.Configuration["Resend:From"]);
builder.Services.AddScoped<IdempotentSends>();
builder.Services.AddScoped<StartRegistrationHandler>();
builder.Services.AddScoped<VerifyRegistrationOtpHandler>();
builder.Services.AddScoped<ResendRegistrationOtpHandler>();
builder.Services.AddScoped<AuthenticateRegistrationHandler>();
builder.Services.AddScoped<ICurrentRegistration, HttpCurrentRegistration>();
builder.Services.AddScoped<GetRegistrationProgressHandler>();
builder.Services.AddScoped<SavePersonalDetailsHandler>();
builder.Services.AddScoped<CheckUsernameAvailabilityHandler>();
builder.Services.AddScoped<SuggestUsernamesHandler>();
builder.Services.AddScoped<SaveUsernameHandler>();
builder.Services.AddScoped<PublicNameCheck>();
builder.Services.AddAccountCreation(builder.Configuration.GetConnectionString("WeCanAccounts")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCanAccounts."));
builder.Services.AddScoped<RequestSignUpReviewHandler>();
// Off by default. Switching it on needs a lawyer's word and a line in the privacy policy first.
builder.Services.AddBanRecords(builder.Configuration.GetValue("BanRecords:Enabled", defaultValue: false),
    builder.Configuration["BanRecords:Key"], builder.Configuration.GetValue<int?>("BanRecords:KeptForMonths"),
    builder.Configuration["Registration:VerificationKey"]);
builder.Services.AddRegistrationCleanup(builder.Configuration.GetConnectionString("WeCanCleanup")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCanCleanup."));
// Cleanup runs by default. Only test hosts turn it off, to keep their database connections few.
if (builder.Configuration.GetValue("RegistrationCleanup:Enabled", defaultValue: true))
{
    builder.Services.AddHostedService<RegistrationCleanupService>();
}
builder.Services.AddSharedRateLimits(builder.Configuration.GetConnectionString("WeCanLimits")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCanLimits."));
// WhatsApp verification codes are paid messages: they send only with an access token and the owner's daily cap.
builder.Services.AddPhoneDelivery(builder.Configuration["WhatsApp:AccessToken"],
    builder.Configuration["WhatsApp:PhoneNumberId"], builder.Configuration["WhatsApp:TemplateName"],
    builder.Configuration["WhatsApp:TemplateLanguage"], builder.Configuration["WhatsApp:ApiVersion"],
    builder.Configuration["WhatsApp:DailyMessageLimit"]);
builder.Services.AddScoped<PhoneCodeDelivery>();
builder.Services.AddScoped<RegistrationCodeDelivery>();
// The authorization server (decision 0003) stays off unless enabled, and then refuses to start without its keys,
// issuer, app return addresses and database roles.
var tokenServer = builder.Configuration.GetValue("TokenServer:Enabled", defaultValue: false);
var bands = new BandSwitch(builder.Configuration.GetValue("Band:Enabled", defaultValue: false));
builder.Services.AddSingleton(bands);
if (tokenServer)
{
    // OpenIddict writes each extracted request at Information and below. It redacts codes, refresh tokens and
    // passwords there but not the PKCE code verifier, and at Debug it redacts nothing. Its categories are therefore
    // held at Warning, whatever the logging configuration says; WeCan records its own security events instead.
    builder.Logging.AddFilter("OpenIddict", LogLevel.Warning);
    builder.Services.AddTokenServer(builder.Configuration.GetSection("TokenServer"),
        builder.Configuration["Authentication:Audience"], builder.Configuration.GetConnectionString("WeCanTokens"),
        builder.Configuration.GetConnectionString("WeCanTokenClients"), builder.Environment.IsDevelopment());
    // The sign-in page checks passwords through its own database role. Without the token server the page has no
    // requests to serve, so nothing here is registered.
    builder.Services.AddPasswordSignIn(builder.Configuration.GetConnectionString("WeCanSignIn") is { Length: > 0 } signIn
        ? signIn
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanSignIn."));
    builder.Services.AddScoped<GetSignInPageHandler>();
    builder.Services.AddScoped<PasswordGate>();
    builder.Services.AddScoped<SignInHandler>();
    // Linking a provider to an existing account, listing and removing links run on their own database role.
    builder.Services.AddProviderLinks(builder.Configuration.GetConnectionString("WeCanProviderLinks") is { Length: > 0 } links
        ? links
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanProviderLinks."));
    builder.Services.AddScoped<SignInMethodNotices>();
    builder.Services.AddScoped<ListSignInMethodsHandler>();
    builder.Services.AddScoped<UnlinkSignInMethodHandler>();
    // Each signed-in device gets a session under the five-device limit, checked again on every code and refresh.
    builder.Services.AddDeviceSessions(builder.Configuration.GetConnectionString("WeCanSessions") is { Length: > 0 } sessions
        ? sessions
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanSessions."));
    builder.Services.AddScoped<DeviceAdmission>();
    builder.Services.AddScoped<ReplaceDeviceHandler>();
    builder.Services.AddScoped<RenewSessionHandler>();
    // Every request with a WeCan access token is checked against its device session.
    builder.Services.AddScoped<CheckSessionHandler>();
    // The account holder's own device list and sign-outs.
    builder.Services.AddScoped<ListSessionsHandler>();
    builder.Services.AddScoped<SignOutSessionHandler>();
    builder.Services.AddScoped<SignOutCurrentSessionHandler>();
    builder.Services.AddScoped<SignOutOtherSessionsHandler>();
    // Proving who is using a session again, before a sensitive change, without a second session.
    builder.Services.AddScoped<StartSessionConfirmationHandler>();
    builder.Services.AddScoped<ConfirmSessionHandler>();
    builder.Services.AddScoped<CompleteSessionConfirmationHandler>();
    // Forgot password: codes go to the account's own contact in the background, so every answer takes the same time.
    builder.Services.AddPasswordReset(builder.Configuration.GetConnectionString("WeCanPasswordReset") is { Length: > 0 } reset
        ? reset
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanPasswordReset."));
    builder.Services.AddSingleton<PasswordResetOutbox>();
    builder.Services.AddScoped<StartPasswordResetHandler>();
    builder.Services.AddScoped<VerifyPasswordResetOtpHandler>();
    builder.Services.AddScoped<CompletePasswordResetHandler>();
    // Adding a first password to a Google or Apple account runs on the same role, the only one that writes passwords.
    builder.Services.AddScoped<AddPasswordHandler>();
    builder.Services.AddScoped<SendPasswordResetCodeHandler>();
    builder.Services.AddHostedService<PasswordResetDeliveryService>();
    // Google and Apple sign-in run on the server through the OpenIddict client, so their secrets never reach the app.
    // Each button appears only once all of that provider's settings are present.
    builder.Services.AddExternalSignIn(builder.Configuration.GetSection("Google"),
        builder.Configuration.GetSection("Apple"), builder.Configuration.GetSection("TokenServer"), builder.Configuration["Authentication:Audience"],
        builder.Configuration.GetConnectionString("WeCanExternalSignIn") is { Length: > 0 } external
            ? external
            : throw new InvalidOperationException("Configure ConnectionStrings:WeCanExternalSignIn."),
        builder.Environment.IsDevelopment());
    builder.Services.AddScoped<ExternalTicketIssuer>();
    builder.Services.AddScoped<CompleteGoogleSignInHandler>();
    builder.Services.AddScoped<CompleteAppleSignInHandler>();
    builder.Services.AddScoped<ExternalSignInHandler>();
    builder.Services.AddScoped<RedeemRegistrationHandoffHandler>();
    // Deleting an account from the app, cancelling on the sign-in page, and completing after 30 days run on their
    // own database role. A linked Apple ID's access is revoked through the Apple client registered above.
    builder.Services.AddAccountDeletion(builder.Configuration.GetConnectionString("WeCanAccountDeletion") is { Length: > 0 } deletion
        ? deletion
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanAccountDeletion."));
    builder.Services.AddScoped<DeletionNotices>();
    builder.Services.AddScoped<ScheduledDeletions>();
    // The account page on the web: deletion without the app, and appeals of suspended and banned people.
    builder.Services.AddScoped<AccountPageOpening>();
    builder.Services.AddScoped<OpenAccountPageHandler>();
    builder.Services.AddScoped<ProveAccountHandler>();
    builder.Services.AddScoped<SendAccountCodeHandler>();
    builder.Services.AddScoped<VerifyAccountCodeHandler>();
    builder.Services.AddScoped<DeleteAccountOnPageHandler>();
    builder.Services.AddScoped<KeepAccountOnPageHandler>();
    builder.Services.AddScoped<SendAppealHandler>();
    builder.Services.AddScoped<RequestAccountDeletionHandler>();
    builder.Services.AddScoped<CancelAccountDeletionHandler>();
    builder.Services.AddScoped<CompleteAccountDeletionsHandler>();
    // Apple's notifications about Apple IDs run on the same role and read Apple's keys through the Apple client.
    builder.Services.AddScoped<ReceiveAppleNotificationHandler>();
    // Deactivating from the app and reactivating on the sign-in page run on the same role.
    builder.Services.AddScoped<DeactivationNotices>();
    builder.Services.AddScoped<DeactivateAccountHandler>();
    builder.Services.AddScoped<ReactivateAccountHandler>();
    // Changing the display name and username runs on its own role, which reaches only the two names.
    builder.Services.AddAccountNames(builder.Configuration.GetConnectionString("WeCanAccountNames") is { Length: > 0 } names
        ? names
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanAccountNames."));
    builder.Services.AddScoped<GetAccountNamesHandler>();
    builder.Services.AddScoped<ChangeDisplayNameHandler>();
    builder.Services.AddScoped<CheckNewUsernameHandler>();
    builder.Services.AddScoped<ChangeUsernameHandler>();
    // The Discovery profile and its choice lists run on their own role, which reads no account data.
    builder.Services.AddDiscoveryProfiles(builder.Configuration.GetConnectionString("WeCanDiscoveryProfile") is { Length: > 0 } discovery
        ? discovery
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanDiscoveryProfile."));
    builder.Services.AddScoped<GetDiscoveryProfileHandler>();
    builder.Services.AddScoped<SaveDiscoveryProfileHandler>();
    builder.Services.AddScoped<ChangeDiscoveryVisibilityHandler>();
    builder.Services.AddScoped<ListInterestsHandler>();
    builder.Services.AddScoped<ListActivityCategoriesHandler>();
    builder.Services.AddScoped<ListLanguagesHandler>();
    builder.Services.AddScoped<SearchAreasHandler>();
    // Photos live in a private Cloudflare bucket. A folder takes its place on a developer's computer only; without
    // either, the app runs and answers that no photo can be added.
    var photoFolder = builder.Configuration["PhotoStorage:Folder"];
    if (!builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(photoFolder))
    {
        throw new InvalidOperationException("PhotoStorage:Folder is for development only. Configure R2 instead.");
    }

    builder.Services.AddProfilePhotos(
        builder.Configuration.GetConnectionString("WeCanPhotos") is { Length: > 0 } photos
            ? photos
            : throw new InvalidOperationException("Configure ConnectionStrings:WeCanPhotos."),
        builder.Configuration.GetSection("R2"), photoFolder, builder.Configuration["TokenServer:Issuer"]);
    builder.Services.AddScoped<ProfilePhotoReader>();
    builder.Services.AddScoped<PhotoUpload>();
    builder.Services.AddScoped<CoverChange>();
    builder.Services.AddScoped<ListProfilePhotosHandler>();
    builder.Services.AddScoped<AddProfilePhotoHandler>();
    builder.Services.AddScoped<OrderProfilePhotosHandler>();
    builder.Services.AddScoped<RemoveProfilePhotoHandler>();
    builder.Services.AddScoped<OpenStoredPhotoHandler>();
    builder.Services.AddScoped<IDiscoveryCleanup, PhotoCleanup>();
    // Blocks, reports and the banned-word filter, which every Discovery feature uses.
    builder.Services.AddSafety(builder.Configuration.GetConnectionString("WeCanSafety") is { Length: > 0 } safety
        ? safety
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanSafety."));
    builder.Services.AddScoped<ListBlocksHandler>();
    builder.Services.AddScoped<BlockUserHandler>();
    builder.Services.AddScoped<UnblockUserHandler>();
    builder.Services.AddScoped<ReportContentHandler>();
    // The feature switches and saved items that the seven Discovery features share.
    builder.Services.AddDiscovery(builder.Configuration.GetConnectionString("WeCanDiscovery") is { Length: > 0 } shared
        ? shared
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanDiscovery."));
    builder.Services.AddScoped<ListDiscoveryFeaturesHandler>();
    builder.Services.AddScoped<ListSavedItemsHandler>();
    builder.Services.AddScoped<ListOwnItemsHandler>();
    builder.Services.AddScoped<GetPlanAllowanceHandler>();
    builder.Services.AddScoped<DiscoveryCardsReader>();
    builder.Services.AddScoped<SearchDiscoveryHandler>();
    builder.Services.AddScoped<GetDiscoveryHomeHandler>();
    builder.Services.AddScoped<SaveItemHandler>();
    builder.Services.AddScoped<RemoveSavedItemHandler>();
    // Connection requests, and the notifications that every feature leaves events for, run on a role each.
    builder.Services.AddConnections(builder.Configuration.GetConnectionString("WeCanConnections") is { Length: > 0 } connections
        ? connections
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanConnections."));
    builder.Services.AddScoped<ListConnectionRequestsHandler>();
    builder.Services.AddScoped<SendConnectionRequestHandler>();
    builder.Services.AddScoped<AcceptConnectionRequestHandler>();
    builder.Services.AddScoped<DeclineConnectionRequestHandler>();
    builder.Services.AddScoped<CancelConnectionRequestHandler>();
    builder.Services.AddScoped<ListConnectionsHandler>();
    builder.Services.AddScoped<RemoveConnectionHandler>();
    builder.Services.AddPeople(builder.Configuration.GetConnectionString("WeCanPeople") is { Length: > 0 } people
        ? people
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanPeople."));
    builder.Services.AddScoped<BrowsePeopleHandler>();
    builder.Services.AddScoped<GetPersonHandler>();
    builder.Services.AddScoped<FindPersonByUsernameHandler>();
    builder.Services.AddScoped<BrowsePeopleCardsHandler>();
    builder.Services.AddScoped<ChoosePersonHandler>();
    builder.Services.AddScoped<UndoPersonChoiceHandler>();
    builder.Services.AddScoped<FeatureGate>();
    builder.Services.AddScoped<PublicTextCheck>();
    builder.Services.AddScoped<KeepPlanTimeHandler>();
    builder.Services.AddActivities(builder.Configuration.GetConnectionString("WeCanActivities") is { Length: > 0 } activities
        ? activities
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanActivities."));
    builder.Services.AddScoped<ActivityPlanCheck>();
    builder.Services.AddScoped<AcceptActivityMemberHandler>();
    builder.Services.AddScoped<BrowseActivitiesHandler>();
    builder.Services.AddScoped<CancelActivityHandler>();
    builder.Services.AddScoped<CreateActivityHandler>();
    builder.Services.AddScoped<DeclineActivityMemberHandler>();
    builder.Services.AddScoped<GetActivityHandler>();
    builder.Services.AddScoped<InviteToActivityHandler>();
    builder.Services.AddScoped<JoinActivityHandler>();
    builder.Services.AddScoped<LeaveActivityHandler>();
    builder.Services.AddScoped<ListActivityMembersHandler>();
    builder.Services.AddScoped<PublishActivityHandler>();
    builder.Services.AddScoped<RemoveActivityMemberHandler>();
    builder.Services.AddScoped<UpdateActivityHandler>();
    // Communities and their members run on their own role. Staff open them through the moderation role.
    builder.Services.AddCommunities(builder.Configuration.GetConnectionString("WeCanCommunities") is { Length: > 0 } communities
        ? communities
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanCommunities."));
    builder.Services.AddScoped<CommunityPlanCheck>();
    builder.Services.AddScoped<AcceptCommunityMemberHandler>();
    builder.Services.AddScoped<BrowseCommunitiesHandler>();
    builder.Services.AddScoped<ChangeCommunityRoleHandler>();
    builder.Services.AddScoped<CloseCommunityHandler>();
    builder.Services.AddScoped<CreateCommunityHandler>();
    builder.Services.AddScoped<CreateCommunityPostHandler>();
    builder.Services.AddScoped<CreateCommunityReplyHandler>();
    builder.Services.AddScoped<DeclineCommunityMemberHandler>();
    builder.Services.AddScoped<DeleteCommunityPostHandler>();
    builder.Services.AddScoped<DeleteCommunityReplyHandler>();
    builder.Services.AddScoped<GetCommunityHandler>();
    builder.Services.AddScoped<SetCommunityCoverHandler>();
    builder.Services.AddScoped<RemoveCommunityCoverHandler>();
    builder.Services.AddScoped<GetCommunityPostHandler>();
    builder.Services.AddScoped<InviteToCommunityHandler>();
    builder.Services.AddScoped<JoinCommunityHandler>();
    builder.Services.AddScoped<LeaveCommunityHandler>();
    builder.Services.AddScoped<ListCommunityMembersHandler>();
    builder.Services.AddScoped<ListCommunityPostsHandler>();
    builder.Services.AddScoped<ListCommunityRepliesHandler>();
    builder.Services.AddScoped<MarkCommunityReadHandler>();
    builder.Services.AddScoped<RemoveCommunityMemberHandler>();
    builder.Services.AddScoped<SubmitCommunityHandler>();
    builder.Services.AddScoped<TransferCommunityHandler>();
    builder.Services.AddScoped<UpdateCommunityHandler>();
    // Events, their registrations and updates run on their own role. Staff publish a first event through the moderation role.
    builder.Services.AddEvents(builder.Configuration.GetConnectionString("WeCanEvents") is { Length: > 0 } events
        ? events
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanEvents."));
    builder.Services.AddScoped<EventPlanCheck>();
    builder.Services.AddScoped<BrowseEventsHandler>();
    builder.Services.AddScoped<CancelEventHandler>();
    builder.Services.AddScoped<CreateEventHandler>();
    builder.Services.AddScoped<GetEventHandler>();
    builder.Services.AddScoped<SetEventCoverHandler>();
    builder.Services.AddScoped<RemoveEventCoverHandler>();
    builder.Services.AddScoped<ListEventRegistrationsHandler>();
    builder.Services.AddScoped<ListEventUpdatesHandler>();
    builder.Services.AddScoped<PublishEventHandler>();
    builder.Services.AddScoped<RegisterForEventHandler>();
    builder.Services.AddScoped<RemoveEventRegistrationHandler>();
    builder.Services.AddScoped<SendEventUpdateHandler>();
    builder.Services.AddScoped<UnregisterFromEventHandler>();
    builder.Services.AddScoped<UpdateEventHandler>();
    // Opportunities run on their own role. Staff publish a listing through the moderation role.
    builder.Services.AddOpportunities(
        builder.Configuration.GetConnectionString("WeCanOpportunities") is { Length: > 0 } opportunities
            ? opportunities
            : throw new InvalidOperationException("Configure ConnectionStrings:WeCanOpportunities."));
    builder.Services.AddScoped<OpportunityCheck>();
    builder.Services.AddScoped<AcceptApplicationHandler>();
    builder.Services.AddScoped<ApplyToOpportunityHandler>();
    builder.Services.AddScoped<BrowseOpportunitiesHandler>();
    builder.Services.AddScoped<CloseOpportunityHandler>();
    builder.Services.AddScoped<CreateOpportunityHandler>();
    builder.Services.AddScoped<DeclineApplicationHandler>();
    builder.Services.AddScoped<GetOpportunityHandler>();
    builder.Services.AddScoped<ListOpportunityApplicationsHandler>();
    builder.Services.AddScoped<ListOpportunityCategoriesHandler>();
    builder.Services.AddScoped<ListSkillsHandler>();
    builder.Services.AddScoped<PublishOpportunityHandler>();
    builder.Services.AddScoped<UpdateOpportunityHandler>();
    builder.Services.AddScoped<WithdrawApplicationHandler>();
    // Fitness bands stay off until the owner opens them. Until then neither their role nor their services exist here.
    if (bands.IsOn)
    {
        builder.Services.AddBands(builder.Configuration.GetConnectionString("WeCanBand") is { Length: > 0 } band
            ? band
            : throw new InvalidOperationException("Configure ConnectionStrings:WeCanBand."));
        builder.Services.AddScoped<ChangeBandPermissionHandler>();
        builder.Services.AddScoped<ConnectBandHandler>();
        builder.Services.AddScoped<DeleteBandDataHandler>();
        builder.Services.AddScoped<DisconnectBandHandler>();
        builder.Services.AddScoped<GetBandHandler>();
        builder.Services.AddScoped<GetBandDayHandler>();
        builder.Services.AddScoped<SaveBandReadingsHandler>();
    }

    // Places are read by the app on their own role. Without an address of the source, they are not refreshed.
    builder.Services.AddPlaces(builder.Configuration.GetConnectionString("WeCanPlaces") is { Length: > 0 } places
        ? places
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanPlaces."),
        builder.Configuration["Places:SourceUrl"]);
    builder.Services.AddScoped<BrowsePlacesHandler>();
    builder.Services.AddScoped<GetPlaceHandler>();
    builder.Services.AddScoped<ListPlaceCategoriesHandler>();
    if (builder.Configuration["Places:SourceUrl"] is { Length: > 0 })
    {
        builder.Services.AddScoped<RefreshPlacesHandler>();
        if (builder.Configuration.GetValue("RegistrationCleanup:Enabled", defaultValue: true))
        {
            builder.Services.AddHostedService<PlaceRefreshService>();
        }
    }

    builder.Services.AddNow(builder.Configuration.GetConnectionString("WeCanNow") is { Length: > 0 } now
        ? now
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanNow."));
    builder.Services.AddScoped<AcceptNowInvitationHandler>();
    builder.Services.AddScoped<BrowseNowSessionsHandler>();
    builder.Services.AddScoped<CancelNowInvitationHandler>();
    builder.Services.AddScoped<DeclineNowInvitationHandler>();
    builder.Services.AddScoped<EndNowSessionHandler>();
    builder.Services.AddScoped<ExtendNowSessionHandler>();
    builder.Services.AddScoped<GetNowInvitationHandler>();
    builder.Services.AddScoped<GetNowSessionHandler>();
    builder.Services.AddScoped<GetOwnNowHandler>();
    builder.Services.AddScoped<KeepNowTimeHandler>();
    builder.Services.AddScoped<ListNowInvitationsHandler>();
    builder.Services.AddScoped<PauseNowSessionHandler>();
    builder.Services.AddScoped<ResumeNowSessionHandler>();
    builder.Services.AddScoped<SendNowInvitationHandler>();
    builder.Services.AddScoped<StartNowSessionHandler>();
    builder.Services.AddNotifications(builder.Configuration.GetConnectionString("WeCanNotifications") is { Length: > 0 } notifications
        ? notifications
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanNotifications."));
    builder.Services.AddScoped<ListNotificationsHandler>();
    builder.Services.AddScoped<MarkNotificationReadHandler>();
    builder.Services.AddScoped<MarkNotificationsReadHandler>();
    builder.Services.AddScoped<NotificationSubjects>();

    // Alerts on the phone need the key of a Google service account. Without it notifications stay in the app.
    var pushCredentials = builder.Configuration["Push:CredentialsPath"];
    builder.Services.AddPhoneAlerts(pushCredentials);
    builder.Services.AddScoped<GetNotificationSettingsHandler>();
    builder.Services.AddScoped<SaveNotificationSettingsHandler>();
    builder.Services.AddScoped<GetQuietHoursHandler>();
    builder.Services.AddScoped<SaveQuietHoursHandler>();
    builder.Services.AddScoped<RegisterPhoneHandler>();
    builder.Services.AddScoped<RemovePhoneHandler>();
    builder.Services.AddScoped<SendPhoneAlertsHandler>();
    builder.Services.AddScoped<DispatchEventsHandler>();
    // Text chat, and the live connection that tells an open app what to read again (decision 0005).
    builder.Services.AddChat(builder.Configuration.GetConnectionString("WeCanChat") is { Length: > 0 } chat
        ? chat
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanChat."));
    builder.Services.AddScoped<ListConversationsHandler>();
    builder.Services.AddScoped<GetConversationHandler>();
    builder.Services.AddScoped<ReadMessagesHandler>();
    builder.Services.AddScoped<SendMessageHandler>();
    builder.Services.AddScoped<MarkConversationReadHandler>();
    builder.Services.AddScoped<LeaveConversationHandler>();
    builder.Services.AddScoped<MuteConversationHandler>();
    builder.Services.AddScoped<DeleteMessageHandler>();
    builder.Services.AddScoped<SignalTypingHandler>();
    builder.Services.AddSingleton<LiveConnections>();
    // The app says only in which chat it types, so anything larger than that is refused.
    builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 1024);
    // The team's own accounts and sign-in for the staff dashboard, apart from every app account (decision 0006).
    builder.Services.AddStaff(builder.Configuration.GetConnectionString("WeCanStaff") is { Length: > 0 } staff
        ? staff
        : throw new InvalidOperationException("Configure ConnectionStrings:WeCanStaff."),
        builder.Configuration["Staff:DashboardUrl"], builder.Environment.IsDevelopment());
    builder.Services.AddScoped<StaffInvitationIssuer>();
    builder.Services.AddScoped<AuthenticateStaffHandler>();
    builder.Services.AddScoped<SignInStaffHandler>();
    builder.Services.AddScoped<GetCurrentStaffHandler>();
    builder.Services.AddScoped<ConfirmStaffIdentityHandler>();
    builder.Services.AddScoped<SignOutStaffHandler>();
    builder.Services.AddScoped<OpenStaffInvitationHandler>();
    builder.Services.AddScoped<AcceptStaffInvitationHandler>();
    builder.Services.AddScoped<ListStaffHandler>();
    builder.Services.AddScoped<InviteStaffHandler>();
    builder.Services.AddScoped<ResetStaffSignInHandler>();
    builder.Services.AddScoped<CloseStaffAccountHandler>();
    builder.Services.AddScoped<CreateManagerHandler>();

    // The work of staff, on a role that reads reported copies and never a chat.
    builder.Services.AddModeration(
        builder.Configuration.GetConnectionString("WeCanModeration") is { Length: > 0 } moderation
            ? moderation
            : throw new InvalidOperationException("Configure ConnectionStrings:WeCanModeration."));
    builder.Services.AddScoped<ListReviewQueueHandler>();
    builder.Services.AddScoped<GetReportCaseHandler>();
    builder.Services.AddScoped<DismissReportCaseHandler>();
    builder.Services.AddScoped<RemoveReportedContentHandler>();
    builder.Services.AddScoped<GetPhotoCheckHandler>();
    builder.Services.AddScoped<ApprovePhotoHandler>();
    builder.Services.AddScoped<RefusePhotoHandler>();
    builder.Services.AddScoped<GetAppealHandler>();
    builder.Services.AddScoped<DecideAppealHandler>();
    builder.Services.AddScoped<GetSignUpReviewHandler>();
    builder.Services.AddScoped<DecideSignUpReviewHandler>();
    builder.Services.AddScoped<GetContentCheckHandler>();
    builder.Services.AddScoped<ApproveContentHandler>();
    builder.Services.AddScoped<RefuseContentHandler>();
    builder.Services.AddScoped<GetOwnerlessCommunityHandler>();
    builder.Services.AddScoped<NameCommunityOwnerHandler>();
    builder.Services.AddScoped<AddPlaceHandler>();
    builder.Services.AddScoped<CheckPlaceHandler>();
    builder.Services.AddScoped<CorrectPlaceHandler>();
    builder.Services.AddScoped<GetStaffPlaceHandler>();
    builder.Services.AddScoped<HidePlaceHandler>();
    builder.Services.AddScoped<ListPlaceHandler>();
    builder.Services.AddScoped<SetPlaceCoverHandler>();
    builder.Services.AddScoped<RemovePlaceCoverHandler>();
    builder.Services.AddScoped<ListStaffPlacesHandler>();
    builder.Services.AddScoped<RemovePhotoHandler>();
    builder.Services.AddScoped<FindAccountHandler>();
    builder.Services.AddScoped<ReviewAccountHandler>();
    builder.Services.AddScoped<WarnAccountHandler>();
    builder.Services.AddScoped<RequireNewNameHandler>();
    builder.Services.AddScoped<SuspendAccountHandler>();
    builder.Services.AddScoped<BanAccountHandler>();
    builder.Services.AddScoped<LiftAccountRestrictionHandler>();
    builder.Services.AddScoped<ListStaffActionsHandler>();
    builder.Services.AddScoped<ListFeatureSwitchesHandler>();
    builder.Services.AddScoped<SetFeatureSwitchHandler>();
    builder.Services.AddScoped<AlertStaffHandler>();
    builder.Services.AddScoped<ListBannedWordsHandler>();
    builder.Services.AddScoped<AddBannedWordHandler>();
    builder.Services.AddScoped<RemoveBannedWordHandler>();
    builder.Services.AddScoped<GetAccountNoticeHandler>();
    if (builder.Configuration.GetValue("RegistrationCleanup:Enabled", defaultValue: true))
    {
        builder.Services.AddHostedService<SessionCleanupService>();
        builder.Services.AddHostedService<AccountDeletionService>();
        builder.Services.AddHostedService<DiscoveryCleanupService>();
        builder.Services.AddHostedService<NotificationDispatchService>();
        builder.Services.AddHostedService<NowTimeService>();
        builder.Services.AddHostedService<PlanTimeService>();
        builder.Services.AddHostedService<StaffAlertService>();
        builder.Services.AddHostedService<LiveDeliveryService>();
        if (!string.IsNullOrWhiteSpace(pushCredentials))
        {
            builder.Services.AddHostedService<PhoneAlertService>();
        }
    }
}

// Only the sign-in page posts forms. Its anti-forgery cookie never leaves the site, cannot be read by scripts and,
// outside development, is sent only over HTTPS with the __Host- prefix, which also forbids a domain or path.
builder.Services.AddAntiforgery(options =>
{
    var development = builder.Environment.IsDevelopment();
    options.Cookie.Name = development ? "wecan-signin" : "__Host-wecan-signin";
    options.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
    options.Cookie.HttpOnly = true;
    options.Cookie.Path = "/";
    // The page sends DENY and a frame-ancestors policy itself.
    options.SuppressXFrameOptionsHeader = true;
});
builder.Services.Configure<ForwardedHeadersOptions>(options => ConfigureTrustedProxies(options, builder.Configuration));
builder.Services.AddScoped<SaveRegistrationConsentsHandler>();
builder.Services.AddScoped<CompleteRegistrationHandler>();
builder.Services.AddSingleton(_ => PartitionedRateLimiter.Create<HttpContext, string>(context =>
    PerClientAddress(context, RateLimits.RegistrationProfilePerAddressPerHour)));
builder.Services.AddKeyedSingleton(RateLimits.TokenServer, (_, _) =>
    PartitionedRateLimiter.Create<HttpContext, string>(context =>
        PerClientAddress(context, RateLimits.TokenServerPerAddressPerHour)));
builder.Services.AddKeyedSingleton(RateLimits.StaffAddress, (_, _) =>
    PartitionedRateLimiter.Create<HttpContext, string>(context =>
        PerClientAddress(context, RateLimits.StaffPerAddressPerHour)));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimits.RegistrationSend, context => PerClientAddress(context,
        RateLimits.RegistrationSendPerHour));
    options.AddPolicy(RateLimits.RegistrationVerify, context => PerClientAddress(context,
        RateLimits.RegistrationVerifyPerHour));
    options.AddPolicy(RateLimits.SignIn, context => PerClientAddress(context, RateLimits.SignInPerAddressPerHour));
    options.AddPolicy(RateLimits.PasswordReset, context => PerClientAddress(context,
        RateLimits.PasswordResetPerAddressPerHour));
    options.AddPolicy(RateLimits.AppleNotifications, context => PerClientAddress(context,
        RateLimits.AppleNotificationsPerAddressPerHour));
    options.AddPolicy(RateLimits.RegistrationProfile, context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationAuthentication.Access(context.User)?.DraftId.ToString("D") ?? "unverified",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = RateLimits.RegistrationProfilePerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.AddPolicy(RateLimits.UsernameCheck, context => PerAccount(context,
        RateLimits.UsernameChecksPerAccountPerMinute));
    options.AddPolicy(RateLimits.SessionConfirmation, context => PerAccount(context,
        RateLimits.SessionConfirmationsPerAccountPerMinute));
    options.AddPolicy(RateLimits.Discovery, context => PerAccount(context, RateLimits.DiscoveryPerAccountPerMinute));
    options.AddPolicy(RateLimits.Chat, context => PerAccount(context, RateLimits.ChatPerAccountPerMinute));
    options.AddPolicy(RateLimits.Band, context => PerAccount(context, RateLimits.BandPerAccountPerMinute));
    options.AddPolicy(RateLimits.Media, context => PerClientAddress(context, RateLimits.MediaPerAddressPerHour));
    options.AddPolicy(RateLimits.StaffSignIn, context => PerClientAddress(context,
        RateLimits.StaffSignInPerAddressPerHour));
    options.AddPolicy(RateLimits.Staff, context => PerMinute(
        StaffAuthentication.Access(context.User)?.StaffId.ToString("D"), RateLimits.StaffPerAccountPerMinute));
    options.OnRejected = async (context, _) =>
    {
        SetRetryAfter(context.HttpContext.Response, context.Lease);

        await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
            .WriteAsync(new ProblemDetailsContext { HttpContext = context.HttpContext });
    };
});
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    var problem = context.ProblemDetails;
    problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    // A code chosen by the response's author, such as the exception handler's, is kept.
    problem.Extensions.TryAdd("code", problem.Status switch
    {
        400 => "invalid_input",
        401 when RegistrationAuthentication.IsDraftRoute(context.HttpContext) => "verification_required",
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not_found",
        409 => "conflict",
        429 => "rate_limited",
        503 => "delivery_unavailable",
        >= 500 => "server_error",
        _ => "request_error"
    });
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
// GlobalExceptionHandler logs every failure once, without its message. The middleware's own log entry would repeat
// it with the message, which can quote personal data, so it is turned off.
builder.Services.Configure<ExceptionHandlerOptions>(options => options.SuppressDiagnosticsCallback = _ => true);
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Components ??= new OpenApiComponents();
    document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
    {
        [RegistrationAuthentication.SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "Opaque",
            Description = "Registration token from verify-otp. Valid for one draft for up to 30 minutes."
        },
        [StaffAuthentication.SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "Opaque",
            Description = "Staff bearer from SignInStaff, for the staff dashboard only. An access token of the app never works here."
        },
        ["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Access token (at+jwt) from WeCan's token server, or from the configured external provider. "
                + "A WeCan token stops working as soon as its device is signed out."
        }
    };
    document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
    return Task.CompletedTask;
}).AddOperationTransformer((operation, context, _) =>
{
    if (context.Description.ActionDescriptor.EndpointMetadata.OfType<SharedRateLimitAttribute>()
        .Any(limit => limit.PerInstallation))
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = RateLimits.InstallationHeader,
            In = ParameterLocation.Header,
            Required = false,
            Description = "Optional random UUID the app creates once per installation. Adds a limit of 10 starts per hour per installation. An abuse signal only, not a device identity. A malformed value returns invalid_input.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" }
        });
    }

    // Any operation can meet a temporary database failure, answered by GlobalExceptionHandler with 503 and
    // Retry-After. Operations that already document a 503 of their own keep their description.
    operation.Responses ??= [];
    if (!operation.Responses.TryGetValue("503", out var unavailable))
    {
        unavailable = new OpenApiResponse
        {
            Description = "Service Unavailable",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/problem+json"] = new()
                {
                    Schema = new OpenApiSchemaReference(nameof(ProblemDetails), context.Document)
                }
            }
        };
        operation.Responses["503"] = unavailable;
    }

    if (unavailable is OpenApiResponse response)
    {
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers[HeaderNames.RetryAfter] = new OpenApiHeader
        {
            Description = "Seconds to wait before trying again. Sent with service_unavailable, a temporary failure. It does not say whether a write took effect: repeat a write only with the same Idempotency-Key where the operation accepts one.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.Integer }
        };
    }

    if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
    {
        operation.Security = [];
    }
    else if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>()
        .Any(attribute => attribute.Policy == Policies.EditRegistration))
    {
        operation.Security = [new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(RegistrationAuthentication.SchemeName, context.Document)] = []
        }];
    }
    else if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>()
        .Any(attribute => attribute.Policy is Policies.WorkAsStaff or Policies.ManageStaff))
    {
        operation.Security = [new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(StaffAuthentication.SchemeName, context.Document)] = []
        }];
    }

    return Task.CompletedTask;
}));
// AddTokenServer has already refused an unsafe issuer, so the value is a valid HTTPS origin here.
var accountTokens = new AccountTokens(tokenServer ? new Uri(builder.Configuration["TokenServer:Issuer"]!) : null);
builder.Services.AddSingleton(accountTokens);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddScheme<AuthenticationSchemeOptions, RegistrationAuthentication>(RegistrationAuthentication.SchemeName, _ => { })
    .AddScheme<AuthenticationSchemeOptions, StaffAuthentication>(StaffAuthentication.SchemeName, _ => { })
    .AddJwtBearer(options =>
    {
        // Keep registration and staff credentials out of the account token validator and its diagnostics. Tokens
        // claiming the WeCan issuer go to the token server's own validation; any other token stays with the external
        // provider.
        options.ForwardDefaultSelector = context => RegistrationAuthentication.IsDraftRoute(context)
            ? RegistrationAuthentication.SchemeName
            : StaffAuthentication.IsStaffRoute(context) ? StaffAuthentication.SchemeName
            : accountTokens.ClaimsWeCanIssuer(context) ? DependencyInjection.AccountTokenScheme : null;
        options.Events.OnMessageReceived = context =>
        {
            if (context.Request.Headers.Authorization is { Count: 1 } headers
                && headers[0] is { } value && !value.Contains('.', StringComparison.Ordinal))
            {
                context.NoResult();
            }

            return Task.CompletedTask;
        };
        options.Authority = builder.Configuration["Authentication:Authority"];
        options.Audience = builder.Configuration["Authentication:Audience"];
        options.TokenValidationParameters.ValidTypes = ["at+jwt", "application/at+jwt"];
        options.MapInboundClaims = false;
        options.IncludeErrorDetails = false;
    });
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Validate(options => Uri.TryCreate(options.Authority, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
        && !string.IsNullOrWhiteSpace(options.Audience),
        "Configure an HTTPS Authentication:Authority and Authentication:Audience.")
    .ValidateOnStart();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.EditRegistration, policy => policy
        .AddAuthenticationSchemes(RegistrationAuthentication.SchemeName)
        .RequireAuthenticatedUser()
        .RequireAssertion(context => RegistrationAuthentication.Access(context.User) is not null))
    .AddPolicy(Policies.ReadOwnProfile, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.ReadOwnProfile)))
    .AddPolicy(Policies.UseDiscovery, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.UseDiscovery)))
    .AddPolicy(Policies.UseChat, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.UseChat)))
    .AddPolicy(Policies.UseBand, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.UseBand)))
    .AddPolicy(Policies.ManageOwnSessions, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.ManageOwnSessions)))
    .AddPolicy(Policies.ManageOwnSignInMethods, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.ManageOwnSignInMethods)))
    .AddPolicy(Policies.DeleteOwnAccount, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.DeleteOwnAccount)))
    .AddPolicy(Policies.DeactivateOwnAccount, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.DeactivateOwnAccount)))
    .AddPolicy(Policies.EditOwnProfile, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => HasScope(context.User, Policies.EditOwnProfile)))
    // Only the staff scheme is asked, so a token of the app never reaches these policies.
    .AddPolicy(Policies.WorkAsStaff, policy => policy
        .AddAuthenticationSchemes(StaffAuthentication.SchemeName)
        .RequireAuthenticatedUser()
        .RequireAssertion(context => StaffAuthentication.Access(context.User) is not null))
    .AddPolicy(Policies.ManageStaff, policy => policy
        .AddAuthenticationSchemes(StaffAuthentication.SchemeName)
        .RequireAuthenticatedUser()
        .RequireAssertion(context => StaffAuthentication.Access(context.User) is { IsManager: true }))
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();
if (args is [CreateManagerCommand.Name, ..])
{
    // The startup code stays synchronous, so the architecture tests keep seeing it as the one place that uses
    // Infrastructure.
    Environment.ExitCode = CreateManagerCommand.RunAsync(app.Services, builder.Configuration["email"],
        builder.Configuration["name"], builder.Configuration["username"], builder.Configuration["no-account"],
        Console.Out, CancellationToken.None).GetAwaiter().GetResult();
    ((IDisposable)app).Dispose();
    return;
}

// Outermost, so the logged status is the one the client received.
app.UseHttpLogging();

// Runs first, so every limit and log sees the real client address. Only configured proxies are believed. The
// middleware believes every sender when no proxy is configured, so without configuration it is not added at all.
var forwarding = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
if (forwarding.KnownProxies.Count > 0 || forwarding.KnownIPNetworks.Count > 0)
{
    app.UseForwardedHeaders();
}
app.UseExceptionHandler();
app.UseStatusCodePages();

// Unknown but well-formed bearer values require a database lookup. Bound those requests before
// authentication, then use the verified draft ID for the tighter per-applicant limit below.
var profileAddresses = app.Services.GetRequiredService<PartitionedRateLimiter<HttpContext>>();
app.Use(async (context, next) =>
{
    if (RegistrationAuthentication.IsDraftRoute(context))
    {
        context.Response.Headers.CacheControl = "no-store";
        using var lease = profileAddresses.AttemptAcquire(context);
        if (!lease.IsAcquired)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            SetRetryAfter(context.Response, lease);
            return;
        }
    }

    await next(context);
});
if (tokenServer)
{
    // An unknown staff bearer costs a database lookup, so those requests are bounded before it too.
    var staffAddresses = app.Services.GetRequiredKeyedService<PartitionedRateLimiter<HttpContext>>(
        RateLimits.StaffAddress);
    app.Use(async (context, next) =>
    {
        if (StaffAuthentication.IsStaffRoute(context))
        {
            context.Response.Headers.CacheControl = "no-store";
            using var lease = staffAddresses.AttemptAcquire(context);
            if (!lease.IsAcquired)
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                SetRetryAfter(context.Response, lease);
                return;
            }
        }

        await next(context);
    });

    // The token server answers its endpoints during authentication, before routing and the rate limiter, so they
    // are bounded here. The sign-in page adds its own limits on top.
    var tokenAddresses = app.Services.GetRequiredKeyedService<PartitionedRateLimiter<HttpContext>>(
        RateLimits.TokenServer);
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/connect", StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments("/.well-known", StringComparison.OrdinalIgnoreCase))
        {
            using var lease = tokenAddresses.AttemptAcquire(context);
            if (!lease.IsAcquired)
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                SetRetryAfter(context.Response, lease);
                return;
            }
        }

        await next(context);
    });
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
if (tokenServer)
{
    // WebSockets only: one request, checked once, whose server keeps it, so no sticky routing is needed. The token is
    // accepted in the header alone and never in the address, and the connection ends when the token does.
    app.MapHub<LiveHub>(LiveHub.Route, options =>
    {
        options.Transports = HttpTransportType.WebSockets;
        options.CloseOnAuthenticationExpiration = true;
    }).RequireRateLimiting(RateLimits.Chat);
}

app.Run();

// A scope claim holds space-separated scopes; each is compared exactly.
static bool HasScope(System.Security.Claims.ClaimsPrincipal user, string scope) => user.FindAll("scope")
    .Any(claim => claim.Value.Split(' ').Contains(scope, StringComparer.Ordinal));

static void SetRetryAfter(HttpResponse response, RateLimitLease lease)
{
    if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
    {
        response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
    }
}

// Fixed hourly window per client address. Configure trusted forwarded headers before running behind a proxy.
static RateLimitPartition<string> PerClientAddress(HttpContext context, int permitsPerHour) =>
    RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitsPerHour,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0
        });

static RateLimitPartition<string> PerAccount(HttpContext context, int permitsPerMinute) =>
    PerMinute(context.User.FindFirst("sub")?.Value, permitsPerMinute);

// Fixed window of one minute per account.
static RateLimitPartition<string> PerMinute(string? account, int permitsPerMinute) =>
    RateLimitPartition.GetFixedWindowLimiter(account ?? "unverified",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitsPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });

// Trusts X-Forwarded-For and X-Forwarded-Proto only from the configured proxies. The default loopback entries are
// removed, so with nothing configured no proxy is trusted and a client cannot choose its own address with a header.
static void ConfigureTrustedProxies(ForwardedHeadersOptions options, IConfiguration configuration)
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    foreach (var proxy in Entries(configuration["ForwardedHeaders:KnownProxies"]))
    {
        options.KnownProxies.Add(IPAddress.TryParse(proxy, out var address)
            ? address : throw new InvalidOperationException("ForwardedHeaders:KnownProxies holds an invalid address."));
    }

    foreach (var network in Entries(configuration["ForwardedHeaders:KnownNetworks"]))
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.TryParse(network, out var parsed)
            ? parsed : throw new InvalidOperationException("ForwardedHeaders:KnownNetworks holds an invalid network."));
    }

    // Each trusted hop adds one entry. A chain of a CDN and a load balancer needs 2.
    options.ForwardLimit = configuration.GetValue("ForwardedHeaders:ForwardLimit", 1);
    if (options.ForwardLimit is < 1 or > 5)
    {
        throw new InvalidOperationException("ForwardedHeaders:ForwardLimit must be between 1 and 5.");
    }

    static string[] Entries(string? value) =>
        value?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
}

public partial class Program;
