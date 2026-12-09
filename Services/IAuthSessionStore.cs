using UserManagementApp.Models;

namespace UserManagementApp.Services;

public sealed record AuthSession(string AccessToken, DateTimeOffset ExpiresAtUtc, string Email);

public interface IAuthSessionStore
{
    Task InitializeAsync();

    Task<AuthSession?> GetSessionAsync();

    Task<string?> GetSavedEmailAsync();

    Task SaveSessionAsync(AuthResponse response, string email);

    Task PersistRefreshCookieAsync(IEnumerable<string> setCookieHeaders);

    Task<string> GetRefreshCookieHeaderAsync();

    Task ClearAsync();
}
