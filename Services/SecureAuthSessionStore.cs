using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using UserManagementApp.Models;

namespace UserManagementApp.Services;

public sealed class SecureAuthSessionStore : IAuthSessionStore
{
    private const string SessionKey = "auth_session_v1";
    private const string RefreshCookieKey = "auth_refresh_cookie_v1";
    private const string LegacyAccessTokenKey = "access_token";
    private const string LegacyRefreshTokenKey = "refresh_token";
    private const string LegacyEmailKey = "user_email";
    private const string RefreshCookieName = "refresh_token";
    private const string RefreshCookiePath = "/api/auth";

    private readonly CookieContainer _cookieContainer;
    private readonly Uri _refreshUri;
    private readonly ILogger<SecureAuthSessionStore> _logger;
    private readonly SemaphoreSlim _initializeLock = new(1, 1);
    private readonly SemaphoreSlim _storageLock = new(1, 1);
    private AuthSession? _session;
    private volatile bool _initialized;

    public SecureAuthSessionStore(
        CookieContainer cookieContainer,
        HttpClient httpClient,
        ILogger<SecureAuthSessionStore> logger)
    {
        _cookieContainer = cookieContainer;
        _logger = logger;
        _refreshUri = new Uri(httpClient.BaseAddress
            ?? throw new InvalidOperationException("The API base address is not configured."),
            "api/auth/refresh");
    }

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        await _initializeLock.WaitAsync();
        try
        {
            if (_initialized)
            {
                return;
            }

            var serializedSession = await SecureStorage.GetAsync(SessionKey);
            if (!string.IsNullOrWhiteSpace(serializedSession))
            {
                try
                {
                    _session = JsonSerializer.Deserialize<AuthSession>(serializedSession)
                        ?? throw new JsonException("The saved session is empty.");
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "The saved authentication session is invalid and will be removed.");
                    SecureStorage.Remove(SessionKey);
                }
            }

            var hasActiveRefreshCookie = false;
            var serializedCookie = await SecureStorage.GetAsync(RefreshCookieKey);
            if (!string.IsNullOrWhiteSpace(serializedCookie))
            {
                try
                {
                    var storedCookie = JsonSerializer.Deserialize<StoredRefreshCookie>(serializedCookie)
                        ?? throw new JsonException("The saved refresh cookie is empty.");

                    if (!string.IsNullOrWhiteSpace(storedCookie.Value)
                        && storedCookie.ExpiresAtUtc > DateTimeOffset.UtcNow)
                    {
                        var cookie = new Cookie(RefreshCookieName, storedCookie.Value, RefreshCookiePath)
                        {
                            Expires = storedCookie.ExpiresAtUtc.UtcDateTime,
                            HttpOnly = true,
                            Secure = true
                        };
                        _cookieContainer.Add(_refreshUri, cookie);
                        hasActiveRefreshCookie = true;
                    }
                    else
                    {
                        SecureStorage.Remove(RefreshCookieKey);
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "The saved refresh cookie is invalid and will be removed.");
                    SecureStorage.Remove(RefreshCookieKey);
                }
            }

            if (_session is null)
            {
                SecureStorage.Remove(LegacyAccessTokenKey);
                SecureStorage.Remove(LegacyRefreshTokenKey);
                if (!hasActiveRefreshCookie)
                {
                    SecureStorage.Remove(LegacyEmailKey);
                }
            }
            else
            {
                await SecureStorage.SetAsync(LegacyEmailKey, _session.Email);
            }

            _initialized = true;
        }
        finally
        {
            _initializeLock.Release();
        }
    }

    public async Task<AuthSession?> GetSessionAsync()
    {
        await InitializeAsync();
        return _session;
    }

    public async Task<string?> GetSavedEmailAsync()
    {
        await InitializeAsync();
        return _session?.Email ?? await SecureStorage.GetAsync(LegacyEmailKey);
    }

    public async Task SaveSessionAsync(AuthResponse response, string email)
    {
        await InitializeAsync();

        var session = new AuthSession(response.AccessToken, response.ExpiresAtUtc, email);
        var serialized = JsonSerializer.Serialize(session);

        await _storageLock.WaitAsync();
        try
        {
            await SecureStorage.SetAsync(SessionKey, serialized);
            _session = session;
            await SecureStorage.SetAsync(LegacyEmailKey, session.Email);
            SecureStorage.Remove(LegacyAccessTokenKey);
            SecureStorage.Remove(LegacyRefreshTokenKey);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    public async Task PersistRefreshCookieAsync(IEnumerable<string> setCookieHeaders)
    {
        await InitializeAsync();

        await _storageLock.WaitAsync();
        try
        {
            var refreshCookieChanged = false;
            foreach (var header in setCookieHeaders)
            {
                var nameSeparator = header.IndexOf('=');
                var attributesSeparator = header.IndexOf(';');
                if (nameSeparator <= 0
                    || (attributesSeparator >= 0 && nameSeparator > attributesSeparator)
                    || !header[..nameSeparator].Trim().Equals(
                        RefreshCookieName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                _cookieContainer.SetCookies(_refreshUri, header);
                refreshCookieChanged = true;
            }

            if (!refreshCookieChanged)
            {
                return;
            }

            var cookie = _cookieContainer.GetCookies(_refreshUri)[RefreshCookieName];
            if (cookie is null || cookie.Expired)
            {
                SecureStorage.Remove(RefreshCookieKey);
                return;
            }

            if (cookie.Expires == DateTime.MinValue)
            {
                throw new InvalidDataException("The API refresh cookie must have an expiration.");
            }

            var storedCookie = new StoredRefreshCookie(
                cookie.Value,
                new DateTimeOffset(cookie.Expires.ToUniversalTime()));

            await SecureStorage.SetAsync(RefreshCookieKey, JsonSerializer.Serialize(storedCookie));
        }
        finally
        {
            _storageLock.Release();
        }
    }

    public async Task<string> GetRefreshCookieHeaderAsync()
    {
        await InitializeAsync();
        var cookie = _cookieContainer.GetCookies(_refreshUri)[RefreshCookieName];
        return cookie is null ? string.Empty : $"{cookie.Name}={cookie.Value}";
    }

    public async Task ClearAsync()
    {
        await InitializeAsync();

        await _storageLock.WaitAsync();
        try
        {
            SecureStorage.Remove(SessionKey);
            SecureStorage.Remove(RefreshCookieKey);
            SecureStorage.Remove(LegacyAccessTokenKey);
            SecureStorage.Remove(LegacyRefreshTokenKey);
            SecureStorage.Remove(LegacyEmailKey);
            _session = null;

            var expiredCookie = new Cookie(RefreshCookieName, string.Empty, RefreshCookiePath)
            {
                Expires = DateTime.UtcNow.AddDays(-1),
                HttpOnly = true,
                Secure = true
            };
            _cookieContainer.Add(_refreshUri, expiredCookie);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    private sealed record StoredRefreshCookie(string Value, DateTimeOffset ExpiresAtUtc);
}
