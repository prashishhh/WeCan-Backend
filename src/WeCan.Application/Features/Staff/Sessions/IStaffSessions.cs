namespace WeCan.Application.Features.Staff.Sessions;

/// <summary>Staff sign-ins and sessions, on the staff role.</summary>
public interface IStaffSessions
{
    /// <summary>
    /// Checks the three parts together and, when all are right, starts a session and records the sign-in. A wrong part
    /// returns null without saying which, and costs the same work for an unknown address.
    /// </summary>
    /// <param name="attempt">What the person entered.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    Task<StartedStaffSession?> StartAsync(StaffSignInAttempt attempt, CancellationToken cancellationToken);

    /// <summary>Finds the live session of a bearer and notes that it was used. Returns null when there is none.</summary>
    Task<StaffAccess?> FindAsync(byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Renews the confirmation of a live session. Returns false when the code is wrong or was used before.</summary>
    Task<bool> ConfirmAsync(Guid sessionId, string code, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ends one session. Ending it again changes nothing.</summary>
    Task EndAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>One sign-in attempt that passed the limits.</summary>
/// <param name="EmailLookupKey">The case-insensitive form of the address.</param>
/// <param name="Password">The entered password, never logged.</param>
/// <param name="Code">The entered authenticator code.</param>
/// <param name="TokenVerifier">The keyed verifier of the bearer that the session gets.</param>
/// <param name="At">The time of the attempt.</param>
public sealed record StaffSignInAttempt(string EmailLookupKey, string Password, string Code, byte[] TokenVerifier,
    DateTimeOffset At);

/// <summary>A session that has just started.</summary>
/// <param name="StaffId">The staff account.</param>
/// <param name="ExpiresAt">When it ends at the latest.</param>
public sealed record StartedStaffSession(Guid StaffId, DateTimeOffset ExpiresAt);
