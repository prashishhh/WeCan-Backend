using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.GetCurrentUser;

public interface IUserReader
{
    Task<User?> FindAsync(string issuer, string subject, CancellationToken cancellationToken);
}
