using UserManagementApp.Models;

namespace UserManagementApp.Services;

public interface IUserIdentityService
{
    Task<CurrentUserResponse?> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}
