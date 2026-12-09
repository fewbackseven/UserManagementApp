using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;

namespace UserManagementApp.Services;

public sealed class UserIdentityService : IUserIdentityService
{
    private readonly HttpClient _httpClient;
    private readonly IAuthService _authService;
    private readonly ILogger<UserIdentityService> _logger;

    public UserIdentityService(
        HttpClient httpClient,
        IAuthService authService,
        ILogger<UserIdentityService> logger)
    {
        _httpClient = httpClient;
        _authService = authService;
        _logger = logger;
    }

    public async Task<CurrentUserResponse?> GetCurrentUserAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var accessToken = await _authService.GetValidAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                return null;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, "whoami");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogInformation(
                    "The identity endpoint returned {StatusCode}; admin-only controls remain unavailable.",
                    response.StatusCode);
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CurrentUserResponse>(
                cancellationToken: cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to retrieve the current user identity.");
            return null;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "The identity endpoint returned an invalid response.");
            return null;
        }
        catch (AuthApiException ex)
        {
            _logger.LogWarning(
                "Unable to verify the current user identity. Status: {StatusCode}.",
                ex.StatusCode);
            return null;
        }
    }
}
