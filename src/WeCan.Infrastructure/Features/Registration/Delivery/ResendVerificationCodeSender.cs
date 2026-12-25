using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using System.Globalization;
using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>
/// Sends verification codes, welcome messages, new-device notices and password reset emails through the Resend email
/// API. Intended for development only.
/// </summary>
/// <remarks>
/// Each send is a single attempt with a short timeout. A failed attempt reports the code as undelivered instead of
/// retrying, so a slow provider can never cause duplicate emails. Logs record only the HTTP status, never the
/// address, the code, the username or the message body.
/// </remarks>
internal sealed partial class ResendVerificationCodeSender(
    HttpClient client,
    ResendOptions options,
    ILogger<ResendVerificationCodeSender> logger,
    TimeSpan? timeout = null)
    : IVerificationCodeSender, IWelcomeEmailSender, INewDeviceEmailSender, IPasswordResetEmailSender,
        ISignInMethodEmailSender, IAccountDeletionEmailSender, IAccountDeactivationEmailSender,
        IStaffInvitationEmailSender, IModerationEmailSender, IStaffAlertEmailSender
{
    internal static readonly Uri Endpoint = new("https://api.resend.com/emails");
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken)
    {
        var minutes = (int)expiresIn.TotalMinutes;
        var message = new ResendMessage(
            options.From,
            [email],
            "Your WeCan verification code",
            $"Your WeCan verification code is {code}. It expires in {minutes} minutes.\n\n"
                + "If you did not try to create a WeCan account, ignore this email. Never share this code.",
            $"<p>Your WeCan verification code is</p><p style=\"font-size:24px;font-weight:bold;letter-spacing:4px\">{code}</p>"
                + $"<p>It expires in {minutes} minutes.</p>"
                + "<p>If you did not try to create a WeCan account, ignore this email. Never share this code.</p>");

        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendWelcomeAsync(string email, string username, CancellationToken cancellationToken)
    {
        // The username is limited to ASCII letters, digits, underscores and periods, so it needs no HTML escaping.
        var message = new ResendMessage(
            options.From,
            [email],
            "Welcome to WeCan",
            $"Your WeCan account @{username} is ready. Sign in to the WeCan app to get started.\n\n"
                + "If you did not create this account, contact WeCan support.",
            $"<p>Your WeCan account <strong>@{username}</strong> is ready.</p>"
                + "<p>Sign in to the WeCan app to get started.</p>"
                + "<p>If you did not create this account, contact WeCan support.</p>");
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendNewDeviceAsync(string email, string deviceLabel, DateTimeOffset signedInAt,
        CancellationToken cancellationToken)
    {
        // The label comes from a fixed list of device kinds, so it needs no HTML escaping. The time is stated in UTC
        // because the server does not know the reader's time zone.
        var when = signedInAt.UtcDateTime.ToString("d MMMM yyyy 'at' HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var message = new ResendMessage(
            options.From,
            [email],
            "New sign-in to your WeCan account",
            $"Your WeCan account was signed in on a new device: {deviceLabel}, on {when}.\n\n"
                + "If this was you, there is nothing to do. If it was not, open the WeCan app, go to your devices and "
                + "sign that device out.",
            $"<p>Your WeCan account was signed in on a new device: <strong>{deviceLabel}</strong>, on {when}.</p>"
                + "<p>If this was you, there is nothing to do. If it was not, open the WeCan app, go to your devices "
                + "and sign that device out.</p>");
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendPasswordResetCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken)
    {
        var minutes = (int)expiresIn.TotalMinutes;
        var message = new ResendMessage(
            options.From,
            [email],
            "Your WeCan password reset code",
            $"Your WeCan password reset code is {code}. It expires in {minutes} minutes.\n\n"
                + "If you did not ask to reset your password, ignore this email: your password stays the same. "
                + "Never share this code.",
            $"<p>Your WeCan password reset code is</p><p style=\"font-size:24px;font-weight:bold;letter-spacing:4px\">{code}</p>"
                + $"<p>It expires in {minutes} minutes.</p>"
                + "<p>If you did not ask to reset your password, ignore this email: your password stays the same. "
                + "Never share this code.</p>");
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendPasswordChangedAsync(string email, DateTimeOffset changedAt,
        CancellationToken cancellationToken)
    {
        // Stated in UTC because the server does not know the reader's time zone.
        var when = changedAt.UtcDateTime.ToString("d MMMM yyyy 'at' HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var message = new ResendMessage(
            options.From,
            [email],
            "Your WeCan password was changed",
            $"The password of your WeCan account was changed on {when}, and every device was signed out.\n\n"
                + "If this was you, sign in again with the new password. If it was not, reset your password from the "
                + "WeCan app straight away and contact WeCan support.",
            $"<p>The password of your WeCan account was changed on {when}, and every device was signed out.</p>"
                + "<p>If this was you, sign in again with the new password. If it was not, reset your password from "
                + "the WeCan app straight away and contact WeCan support.</p>");
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendPasswordAddedAsync(string email, DateTimeOffset addedAt,
        CancellationToken cancellationToken)
    {
        // Stated in UTC because the server does not know the reader's time zone.
        var when = addedAt.UtcDateTime.ToString("d MMMM yyyy 'at' HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var message = new ResendMessage(
            options.From,
            [email],
            "A password was added to your WeCan account",
            $"A password was added to your WeCan account on {when}. You can now also sign in with this email address "
                + "and the password.\n\nIf this was not you, reset your password from the WeCan app straight away "
                + "and contact WeCan support.",
            $"<p>A password was added to your WeCan account on {when}. You can now also sign in with this email "
                + "address and the password.</p><p>If this was not you, reset your password from the WeCan app "
                + "straight away and contact WeCan support.</p>");
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendSignInMethodChangedAsync(string email, string providerName, bool linked,
        DateTimeOffset changedAt, CancellationToken cancellationToken)
    {
        // The provider name is Google or Apple, never input, so it needs no HTML escaping. Stated in UTC because the
        // server does not know the reader's time zone.
        var when = changedAt.UtcDateTime.ToString("d MMMM yyyy 'at' HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var message = linked
            ? new ResendMessage(
                options.From,
                [email],
                $"{providerName} was linked to your WeCan account",
                $"{providerName} sign-in was linked to your WeCan account on {when}, after your password was entered. "
                    + $"You can now sign in with {providerName} too.\n\n"
                    + "If this was not you, change your password from the WeCan app straight away, remove "
                    + $"{providerName} under sign-in methods, and contact WeCan support.",
                $"<p><strong>{providerName}</strong> sign-in was linked to your WeCan account on {when}, after your "
                    + $"password was entered. You can now sign in with {providerName} too.</p>"
                    + "<p>If this was not you, change your password from the WeCan app straight away, remove "
                    + $"{providerName} under sign-in methods, and contact WeCan support.</p>")
            : new ResendMessage(
                options.From,
                [email],
                $"{providerName} was removed from your WeCan account",
                $"{providerName} sign-in was removed from your WeCan account on {when}. Your devices stay signed in.\n\n"
                    + "If this was not you, open the WeCan app, sign out your other devices and contact WeCan support.",
                $"<p><strong>{providerName}</strong> sign-in was removed from your WeCan account on {when}. Your "
                    + "devices stay signed in.</p>"
                    + "<p>If this was not you, open the WeCan app, sign out your other devices and contact WeCan "
                    + "support.</p>");
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendDeletionNoticeAsync(string email, DeletionNotice notice, DateTimeOffset deletesAt,
        CancellationToken cancellationToken)
    {
        // Dates in UTC, because the server does not know the reader's time zone. No value here comes from input.
        var date = deletesAt.UtcDateTime.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        var message = notice switch
        {
            DeletionNotice.Requested => new ResendMessage(
                options.From,
                [email],
                "Your WeCan account will be deleted",
                $"You asked to delete your WeCan account. It will be deleted on {date}, and every device was signed "
                    + "out.\n\nTo keep your account, sign in to the WeCan app before then and choose Keep my account. "
                    + "Signing in alone does not stop the deletion.\n\nIf this was not you, sign in, keep your account, "
                    + "change your password and contact WeCan support.",
                $"<p>You asked to delete your WeCan account. It will be deleted on <strong>{date}</strong>, and every "
                    + "device was signed out.</p><p>To keep your account, sign in to the WeCan app before then and "
                    + "choose <strong>Keep my account</strong>. Signing in alone does not stop the deletion.</p>"
                    + "<p>If this was not you, sign in, keep your account, change your password and contact WeCan "
                    + "support.</p>"),
            DeletionNotice.Cancelled => new ResendMessage(
                options.From,
                [email],
                "Your WeCan account will not be deleted",
                "You signed in and chose to keep your WeCan account, so it will not be deleted.\n\n"
                    + "If this was not you, change your password from the WeCan app straight away and contact WeCan "
                    + "support.",
                "<p>You signed in and chose to keep your WeCan account, so it will not be deleted.</p>"
                    + "<p>If this was not you, change your password from the WeCan app straight away and contact "
                    + "WeCan support.</p>"),
            DeletionNotice.Completed => new ResendMessage(
                options.From,
                [email],
                "Your WeCan account was deleted",
                "Your WeCan account and its personal data were deleted, as you asked 30 days ago. This is the last "
                    + "message WeCan sends to this address about it.",
                "<p>Your WeCan account and its personal data were deleted, as you asked 30 days ago. This is the "
                    + "last message WeCan sends to this address about it.</p>"),
            DeletionNotice.AppleIdDeleted => new ResendMessage(
                options.From,
                [email],
                "Your WeCan account will be deleted",
                $"The Apple ID you used to sign in to WeCan was deleted, and it was the only way to sign in to your "
                    + $"WeCan account. The account will be deleted on {date}, and every device was signed out.\n\n"
                    + "To keep your account, open the WeCan app before then, choose Forgot password with this email "
                    + "address, set a password, sign in and choose Keep my account.",
                $"<p>The Apple ID you used to sign in to WeCan was deleted, and it was the only way to sign in to your "
                    + $"WeCan account. The account will be deleted on <strong>{date}</strong>, and every device was "
                    + "signed out.</p><p>To keep your account, open the WeCan app before then, choose <strong>Forgot "
                    + "password</strong> with this email address, set a password, sign in and choose <strong>Keep my "
                    + "account</strong>.</p>"),
            _ => throw new ArgumentOutOfRangeException(nameof(notice))
        };
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendDeactivationNoticeAsync(string email, DeactivationNotice notice, DateTimeOffset changedAt,
        CancellationToken cancellationToken)
    {
        var message = notice switch
        {
            DeactivationNotice.Deactivated => new ResendMessage(
                options.From,
                [email],
                "Your WeCan account is deactivated",
                "You deactivated your WeCan account. It is hidden and every device was signed out. Nothing was "
                    + "deleted: your username, details and sign-in methods are kept.\n\nTo use your account again, "
                    + "sign in to the WeCan app and choose Reactivate my account.\n\nIf this was not you, sign in, "
                    + "reactivate your account, change your password and contact WeCan support.",
                "<p>You deactivated your WeCan account. It is hidden and every device was signed out. Nothing was "
                    + "deleted: your username, details and sign-in methods are kept.</p><p>To use your account again, "
                    + "sign in to the WeCan app and choose <strong>Reactivate my account</strong>.</p><p>If this was "
                    + "not you, sign in, reactivate your account, change your password and contact WeCan support.</p>"),
            DeactivationNotice.Reactivated => new ResendMessage(
                options.From,
                [email],
                "Your WeCan account is active again",
                "You signed in and reactivated your WeCan account.\n\nIf this was not you, change your password "
                    + "from the WeCan app straight away and contact WeCan support.",
                "<p>You signed in and reactivated your WeCan account.</p><p>If this was not you, change your "
                    + "password from the WeCan app straight away and contact WeCan support.</p>"),
            _ => throw new ArgumentOutOfRangeException(nameof(notice))
        };
        return SendAsync(message, cancellationToken);
    }

    public Task<bool> SendStaffInvitationAsync(string email, Uri link, TimeSpan expiresIn,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        // The address comes from the configuration and the secret is URL-safe base64, so the link needs no HTML escaping.
        var hours = (int)expiresIn.TotalHours;
        var message = new ResendMessage(
            options.From,
            [email],
            "Set up your WeCan staff account",
            $"Open this link to set up your WeCan staff account:\n\n{link.AbsoluteUri}\n\nIt works once, for {hours} "
                + "hours. You need an authenticator app on your phone.\n\nNever forward this email. If you do not work "
                + "with WeCan, ignore it.",
            $"<p>Open this link to set up your WeCan staff account:</p><p><a href=\"{link.AbsoluteUri}\">Set up my "
                + $"account</a></p><p>It works once, for {hours} hours. You need an authenticator app on your phone.</p>"
                + "<p>Never forward this email. If you do not work with WeCan, ignore it.</p>");
        return SendAsync(message, cancellationToken);
    }

    // One attempt with a deadline. Provider failures are reported, never retried. Caller cancellation propagates.
    public Task<bool> SendModerationNoticeAsync(string email, ModerationNotice notice,
        CancellationToken cancellationToken)
    {
        const string appeal = "If you think this is a mistake, contact WeCan support. A person will look at it again.";
        const string page = "Sign in as always to ask our team to look at it again, or to delete your account.";
        const string rules = "Please keep to the WeCan community rules. Breaking them again can lead to a suspension.";
        var message = notice switch
        {
            ModerationNotice.Warned warned => Plain("A warning about your WeCan account",
                $"Our team reviewed something on your WeCan account and found that it broke our rule on "
                    + $"{RuleText(warned.Rule)}.", rules, appeal),
            ModerationNotice.NewNameRequired required => Plain("Choose a new name for your WeCan account",
                $"Our team removed your {(required.Kind == NameKind.Username ? "username" : "display name")}, because "
                    + $"it broke our rule on {RuleText(required.Rule)}.",
                "Open the app and choose a new one. Until then others see a placeholder. You do not have to wait.",
                "You sign in as before.", appeal),
            // Stated in UTC because the server does not know the reader's time zone.
            ModerationNotice.Suspended suspended => Plain("Your WeCan account is suspended",
                $"Your WeCan account is suspended until {suspended.EndsAt.UtcDateTime.ToString(
                    "d MMMM yyyy 'at' HH:mm 'UTC'", CultureInfo.InvariantCulture)}, because it broke our rule on "
                    + $"{RuleText(suspended.Rule)}.",
                "Until then your profile is hidden and you cannot use WeCan. Nothing was deleted.", page),
            ModerationNotice.Banned banned => Plain("Your WeCan account is banned",
                "Your WeCan account is permanently banned, because it broke our rule on "
                    + $"{RuleText(banned.Rule)}.", "Your profile is hidden and you cannot use WeCan.", page),
            ModerationNotice.RestrictionEnded => Plain("You can use your WeCan account again",
                "The restriction of your WeCan account has ended. You can sign in again.",
                "Your profile stays hidden from others until you show it again in the app."),
            ModerationNotice.AppealRefused => Plain("Our answer to your appeal",
                "Our team looked at your WeCan account again. The suspension or ban stays as it is.",
                "Sign in as always to see until when it lasts, or to delete your account."),
            _ => throw new ArgumentOutOfRangeException(nameof(notice))
        };
        return SendAsync(message, cancellationToken);

        // Every sentence is fixed text, a date or a rule from the list below, so nothing needs HTML escaping.
        ResendMessage Plain(string subject, params string[] paragraphs) => new(options.From, [email], subject,
            string.Join("\n\n", paragraphs), string.Concat(paragraphs.Select(text => $"<p>{text}</p>")));
    }

    public Task<bool> SendStaffAlertAsync(string email, StaffAlert alert, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var lines = new List<string>();
        AddCount(alert.Critical, "new report(s) in which somebody may be in danger now. Look at them at once.");
        AddCount(alert.Urgent, "new urgent report(s). Look at them within one hour.");
        AddCount(alert.Overdue, "report(s) that have waited too long.");
        lines.Add("Open the staff dashboard to read them. This email holds no details on purpose.");
        return SendAsync(new ResendMessage(options.From, [email],
            alert.Critical > 0 ? "WeCan staff: act now" : alert.Urgent > 0 ? "WeCan staff: urgent report"
                : "WeCan staff: a report waits too long",
            string.Join("\n\n", lines), string.Concat(lines.Select(line => $"<p>{line}</p>"))), cancellationToken);

        // Every line is a number and fixed text, so nothing needs HTML escaping.
        void AddCount(int count, string text)
        {
            if (count > 0)
            {
                lines.Add($"{count.ToString(CultureInfo.InvariantCulture)} {text}");
            }
        }
    }

    private static string RuleText(ReportReason rule) => rule switch
    {
        ReportReason.Harassment => "harassment",
        ReportReason.Impersonation => "pretending to be somebody else",
        ReportReason.Scam => "scams and asking for money",
        ReportReason.UnsafeActivity => "putting people in danger",
        ReportReason.ObjectionableContent => "objectionable content",
        ReportReason.UnderAge => "the minimum age of 18",
        ReportReason.ChildAbuse => "protecting children",
        ReportReason.Threat => "threats",
        _ => throw new ArgumentOutOfRangeException(nameof(rule))
    };

    private async Task<bool> SendAsync(ResendMessage message, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(message)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? DefaultTimeout);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            LogRejected(logger, (int)response.StatusCode);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(logger);
            return false;
        }
        catch (HttpRequestException)
        {
            LogUnreachable(logger);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend rejected an email with status {Status}.")]
    private static partial void LogRejected(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend did not answer an email request in time.")]
    private static partial void LogTimedOut(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend could not be reached.")]
    private static partial void LogUnreachable(ILogger logger);

    private sealed record ResendMessage(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string[] To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("html")] string Html);
}
