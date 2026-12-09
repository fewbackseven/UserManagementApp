using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;

namespace UserManagementApp.Services;

public sealed class AuthService : IAuthService
{
    private static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(1);

    private readonly HttpClient _httpClient;
    private readonly AuthPasswordEncryptor _passwordEncryptor;
    private readonly IAuthSessionStore _sessionStore;
    private readonly ILogger<AuthService> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public AuthService(
        HttpClient httpClient,
        AuthPasswordEncryptor passwordEncryptor,
        IAuthSessionStore sessionStore,
        ILogger<AuthService> logger)
    {
        _httpClient = httpClient;
        _passwordEncryptor = passwordEncryptor;
        _sessionStore = sessionStore;
        _logger = logger;
    }

    public Task<AuthResponse> LoginAsync(LoginRequest request) =>
        AuthenticateAsync("login", request.Email, request.Password);

    public Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.UserName))
        {
            throw new ArgumentException("A username is required.", nameof(request));
        }

        return AuthenticateAsync("register", request.Email, request.UserName, request.Password);
    }

    public async Task<string?> GetValidAccessTokenAsync()
    {
        await EnsureInitializedAsync();
        var session = await _sessionStore.GetSessionAsync();

        if (HasUsableAccessToken(session))
        {
            return session!.AccessToken;
        }

        if (string.IsNullOrEmpty(await _sessionStore.GetRefreshCookieHeaderAsync()))
        {
            if (session is not null && session.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                await _sessionStore.ClearAsync();
            }

            return session is not null && session.ExpiresAtUtc > DateTimeOffset.UtcNow
                ? session.AccessToken
                : null;
        }

        await _refreshLock.WaitAsync();
        try
        {
            session = await _sessionStore.GetSessionAsync();
            if (HasUsableAccessToken(session))
            {
                return session!.AccessToken;
            }

            try
            {
                var refreshed = await RefreshSessionAsync(session);
                return refreshed?.AccessToken;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Unable to refresh the authentication session because the API is unavailable.");
                return session is not null && session.ExpiresAtUtc > DateTimeOffset.UtcNow
                    ? session.AccessToken
                    : null;
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                _logger.LogError(ex, "The API returned an invalid refresh response; clearing the saved session.");
                await _sessionStore.ClearAsync();
                return null;
            }
            catch (AuthApiException ex) when (ex.StatusCode != HttpStatusCode.Unauthorized)
            {
                _logger.LogWarning(
                    "Unable to refresh the authentication session. API returned status code {StatusCode}.",
                    (int)ex.StatusCode);
                return session is not null && session.ExpiresAtUtc > DateTimeOffset.UtcNow
                    ? session.AccessToken
                    : null;
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public async Task<bool> LogoutAsync()
    {
        await EnsureInitializedAsync();

        var cookieHeader = await _sessionStore.GetRefreshCookieHeaderAsync();
        if (string.IsNullOrEmpty(cookieHeader))
        {
            await _sessionStore.ClearAsync();
            return true;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout");
            using var response = await SendAuthRequestAsync(request, includeRefreshCookie: true);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to revoke the server authentication session during logout.");
            return false;
        }
        finally
        {
            await _sessionStore.ClearAsync();
        }
    }

    public async Task LogoutAllAsync()
    {
        var accessToken = await GetValidAccessTokenAsync()
            ?? throw new InvalidOperationException("An active session is required to log out all devices.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout-all");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await SendAuthRequestAsync(request, includeRefreshCookie: true);
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response);
        }

        await _sessionStore.ClearAsync();
    }

    private async Task<AuthResponse> AuthenticateAsync(
        string endpoint,
        string? email,
        string? password) =>
        await AuthenticateAsync(endpoint, email, null, password);

    private async Task<AuthResponse> AuthenticateAsync(
        string endpoint,
        string? email,
        string? userName,
        string? password)
    {
        await EnsureInitializedAsync();

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Email and password are required.");
        }

        var publicKey = await GetPublicKeyAsync();
        var encryptedPassword = _passwordEncryptor.Encrypt(password, publicKey);
        var normalizedEmail = email.Trim();

        HttpContent requestContent = userName is null
            ? JsonContent.Create(new LoginRequest
            {
                Email = normalizedEmail,
                Password = encryptedPassword
            })
            : JsonContent.Create(new RegisterRequest
            {
                Email = normalizedEmail,
                UserName = userName.Trim(),
                Password = encryptedPassword
            });

        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/auth/{endpoint}")
        {
            Content = requestContent
        };
        using var response = await SendAuthRequestAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response);
        }

        var authResponse = await response.Content.ReadFromJsonAsync<AuthResponse>()
            ?? throw new InvalidDataException("The API returned an empty authentication response.");

        ValidateAuthResponse(authResponse);

        if (string.IsNullOrEmpty(await _sessionStore.GetRefreshCookieHeaderAsync()))
        {
            await _sessionStore.ClearAsync();
            throw new InvalidDataException("The API did not establish a refresh session.");
        }

        await _sessionStore.SaveSessionAsync(authResponse, normalizedEmail);
        return authResponse;
    }

    private async Task<AuthResponse?> RefreshSessionAsync(AuthSession? currentSession)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/refresh");
        using var response = await SendAuthRequestAsync(request, includeRefreshCookie: true);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await _sessionStore.ClearAsync();
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response);
        }

        var authResponse = await response.Content.ReadFromJsonAsync<AuthResponse>()
            ?? throw new InvalidDataException("The API returned an empty refresh response.");

        ValidateAuthResponse(authResponse);

        if (string.IsNullOrEmpty(await _sessionStore.GetRefreshCookieHeaderAsync()))
        {
            await _sessionStore.ClearAsync();
            throw new InvalidDataException("The API did not renew the refresh session.");
        }

        var email = currentSession?.Email
            ?? await _sessionStore.GetSavedEmailAsync()
            ?? string.Empty;
        await _sessionStore.SaveSessionAsync(authResponse, email);
        return authResponse;
    }

    private async Task<string> GetPublicKeyAsync()
    {
        using var response = await _httpClient.GetAsync("api/auth/public-key");
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response);
        }

        var publicKey = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(publicKey))
        {
            throw new InvalidDataException("The API returned an empty public key.");
        }

        return publicKey;
    }

    private async Task<HttpResponseMessage> SendAuthRequestAsync(
        HttpRequestMessage request,
        bool includeRefreshCookie = false)
    {
        if (includeRefreshCookie)
        {
            var cookieHeader = await _sessionStore.GetRefreshCookieHeaderAsync();
            if (!string.IsNullOrEmpty(cookieHeader))
            {
                request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            }
        }

        var response = await _httpClient.SendAsync(request);
        try
        {
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookieHeaders))
            {
                await _sessionStore.PersistRefreshCookieAsync(setCookieHeaders);
            }
        }
        catch
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    private async Task<AuthApiException> CreateApiExceptionAsync(HttpResponseMessage response)
    {
        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "The email or password is incorrect.",
            HttpStatusCode.Conflict => await ReadErrorMessageAsync(response)
                ?? "An account with that email or username already exists.",
            HttpStatusCode.TooManyRequests => "Too many attempts. Please wait a while and try again.",
            HttpStatusCode.BadRequest => await ReadErrorMessageAsync(response)
                ?? "The API rejected the submitted information.",
            _ when (int)response.StatusCode >= 500 =>
                "The authentication service is temporarily unavailable.",
            _ => "The authentication request could not be completed."
        };

        return new AuthApiException(response.StatusCode, message);
    }

    private static async Task<string?> ReadErrorMessageAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                return LimitErrorMessage(root.GetString());
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var propertyName in new[] { "detail", "title" })
                {
                    if (root.TryGetProperty(propertyName, out var property)
                        && property.ValueKind == JsonValueKind.String)
                    {
                        return LimitErrorMessage(property.GetString());
                    }
                }

                if (root.TryGetProperty("errors", out var errors)
                    && errors.ValueKind == JsonValueKind.Object)
                {
                    foreach (var error in errors.EnumerateObject())
                    {
                        if (error.Value.ValueKind != JsonValueKind.Array)
                        {
                            continue;
                        }

                        foreach (var item in error.Value.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String)
                            {
                                return LimitErrorMessage(item.GetString());
                            }
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            return LimitErrorMessage(content);
        }

        return null;
    }

    private static string? LimitErrorMessage(string? message)
    {
        var trimmed = message?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= 300 ? trimmed : trimmed[..300];
    }

    private static void ValidateAuthResponse(AuthResponse response)
    {
        if (string.IsNullOrWhiteSpace(response.AccessToken)
            || response.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            throw new InvalidDataException("The API returned an invalid authentication token.");
        }
    }

    private static bool HasUsableAccessToken(AuthSession? session) =>
        session is not null
        && session.ExpiresAtUtc > DateTimeOffset.UtcNow + RefreshWindow;

    private async Task EnsureInitializedAsync()
    {
        await _sessionStore.InitializeAsync();
    }
}
