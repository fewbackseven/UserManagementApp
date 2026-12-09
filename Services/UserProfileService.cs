using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;

namespace UserManagementApp.Services;

public sealed class UserProfileService : IUserProfileService
{
    private readonly HttpClient _httpClient;
    private readonly IAuthService _authService;
    private readonly ILogger<UserProfileService> _logger;

    public UserProfileService(
        HttpClient httpClient,
        IAuthService authService,
        ILogger<UserProfileService> logger)
    {
        _httpClient = httpClient;
        _authService = authService;
        _logger = logger;
    }

    public async Task<UserProfileResponse?> GetUserProfileAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var request = await CreateAuthorizedRequestAsync(
            HttpMethod.Get,
            $"api/userprofile/email/{Uri.EscapeDataString(email)}");
        if (request is null)
        {
            return null;
        }

        try
        {
            using (request)
            using (var response = await _httpClient.SendAsync(request))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<UserProfileResponse>();
            }
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to retrieve the user profile.");
            return null;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "The user profile API returned an invalid response.");
            return null;
        }
    }

    public async Task<bool> CreateUserProfileAsync(UserProfileRequest profile)
    {
        var request = await CreateAuthorizedRequestAsync(HttpMethod.Post, "api/userprofile");
        if (request is null)
        {
            return false;
        }

        request.Content = JsonContent.Create(profile);
        try
        {
            using (request)
            using (var response = await _httpClient.SendAsync(request))
            {
                return response.IsSuccessStatusCode;
            }
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to create the user profile.");
            return false;
        }
    }

    public async Task<bool> UpdateUserProfileAsync(string id, UserProfileRequest profile)
    {
        var request = await CreateAuthorizedRequestAsync(
            HttpMethod.Put,
            $"api/userprofile/{Uri.EscapeDataString(id)}");
        if (request is null)
        {
            return false;
        }

        request.Content = JsonContent.Create(profile);
        try
        {
            using (request)
            using (var response = await _httpClient.SendAsync(request))
            {
                return response.IsSuccessStatusCode;
            }
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to update the user profile.");
            return false;
        }
    }

    private async Task<HttpRequestMessage?> CreateAuthorizedRequestAsync(
        HttpMethod method,
        string requestUri)
    {
        var accessToken = await _authService.GetValidAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return null;
        }

        var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }
}
