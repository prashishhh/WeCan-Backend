using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Now.StartNowSession;

/// <summary>Tells others that the caller is free right now.</summary>
public sealed class StartNowSessionHandler(ICurrentCaller caller, IFeatureSwitches switches, IPublicTextFilter filter,
    INowSessions sessions, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The choices, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<StartNowSessionResult> HandleAsync(StartNowSessionCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new StartNowSessionResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new StartNowSessionResult.NotFound();
        }

        if (!NowRules.Lengths.Contains(command.Minutes))
        {
            return new StartNowSessionResult.Invalid("minutes");
        }

        if (Intents(command.Intents) is not { } intents)
        {
            return new StartNowSessionResult.Invalid("intents");
        }

        if (command.Category is not null && !DiscoveryProfileRules.IsChoiceCode(command.Category))
        {
            return new StartNowSessionResult.Invalid("category");
        }

        // An empty note is none, not a wrong one.
        var note = string.IsNullOrWhiteSpace(command.Note) ? null : NowNote.TryCreate(command.Note);
        if (note is null && !string.IsNullOrWhiteSpace(command.Note))
        {
            return new StartNowSessionResult.Invalid("note");
        }

        if (command.AreaCode is not null && !DiscoveryProfileRules.IsChoiceCode(command.AreaCode))
        {
            return new StartNowSessionResult.Invalid("areaCode");
        }

        if (NowCodes.ParseAudience(command.Audience) is not { } audience)
        {
            return new StartNowSessionResult.Invalid("audience");
        }

        if (note?.HasContactDetails() == true)
        {
            return new StartNowSessionResult.ContactDetails();
        }

        if (note is not null && !await filter.AllowsAsync(note.Value, cancellationToken))
        {
            return new StartNowSessionResult.TextNotAllowed();
        }

        var plan = new NowPlan(command.Minutes, intents, command.Category, note, command.AreaCode, audience);
        return await sessions.StartAsync(account.UserId, plan, clock.GetUtcNow(), cancellationToken) switch
        {
            NowStarting.Started started => new StartNowSessionResult.Started(started.SessionId, started.EndsAt),
            NowStarting.AlreadyActive active => new StartNowSessionResult.AlreadyActive(active.SessionId),
            NowStarting.UnknownCategory => new StartNowSessionResult.Invalid("category"),
            NowStarting.UnknownArea => new StartNowSessionResult.Invalid("areaCode"),
            NowStarting.Incomplete incomplete =>
                new StartNowSessionResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            NowStarting.CallerHidden => new StartNowSessionResult.CallerHidden(),
            NowStarting.NotEligible => new StartNowSessionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session start outcome.")
        };
    }

    // At least one. More values than intents exist can only be repeats, so the list is refused before it is read.
    private static List<Intent>? Intents(IReadOnlyList<string?>? codes)
    {
        if (codes is null || codes.Count == 0 || codes.Count > Enum.GetValues<Intent>().Length)
        {
            return null;
        }

        var intents = new List<Intent>(codes.Count);
        foreach (var code in codes)
        {
            if (IntentCodes.Parse(code) is not { } intent || intents.Contains(intent))
            {
                return null;
            }

            intents.Add(intent);
        }

        return intents;
    }
}
