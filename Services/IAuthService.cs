using UserManagementApp.Models;

namespace UserManagementApp.Services
{
    public interface IAuthService
    {
        Task LogoutAllAsync();
        Task<bool> LogoutAsync();
        Task<string?> GetValidAccessTokenAsync();
        Task<AuthResponse> LoginAsync(LoginRequest request);
        Task<AuthResponse> RegisterAsync(RegisterRequest request);
    }
}
