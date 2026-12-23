namespace WeCan.Domain.Features.Registration;

/// <summary>A decision about one consent document version. Values match <c>user_consents.action</c>.</summary>
public enum ConsentAction
{
    /// <summary>Agreement to binding terms, or an opt-in to optional communications.</summary>
    Accept = 1,

    /// <summary>Confirmation that the privacy notice was presented and read.</summary>
    Acknowledge = 2,

    /// <summary>A refused optional permission. Never valid for mandatory documents.</summary>
    Decline = 3,

    /// <summary>A later withdrawal of an earlier decision. Not used during registration.</summary>
    Withdraw = 4
}
