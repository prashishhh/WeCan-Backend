namespace WeCan.Application.Features.Moderation.StaffAlerts;

/// <summary>Tells the team by email that report cases need them.</summary>
public interface IStaffAlertEmailSender
{
    /// <summary>Sends one alert. Returns whether the email provider accepted it.</summary>
    Task<bool> SendStaffAlertAsync(string email, StaffAlert alert, CancellationToken cancellationToken);
}
