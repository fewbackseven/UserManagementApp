using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;

namespace UserManagementApp.Services;

public sealed class LocationService : ILocationService
{
    private readonly HttpClient _httpClient;
    private readonly IAuthService _authService;
    private readonly ILogger<LocationService> _logger;

    public LocationService(
        HttpClient httpClient,
        IAuthService authService,
        ILogger<LocationService> logger)
    {
        _httpClient = httpClient;
        _authService = authService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SharedLocation>> GetLocationsAsync(
        LocationBounds bounds,
        CancellationToken cancellationToken = default)
    {
        ValidateBounds(bounds);

        var longitudeSpan = bounds.East - bounds.West;
        var segmentCount = Math.Max(1, (int)Math.Ceiling(longitudeSpan / 170));
        if (segmentCount == 1)
        {
            return await GetLocationsForBoundsAsync(bounds, cancellationToken);
        }

        var segmentWidth = longitudeSpan / segmentCount;
        var requests = new Task<IReadOnlyList<SharedLocation>>[segmentCount];
        for (var index = 0; index < segmentCount; index++)
        {
            var west = bounds.West + (segmentWidth * index);
            var east = index == segmentCount - 1
                ? bounds.East
                : bounds.West + (segmentWidth * (index + 1));
            requests[index] = GetLocationsForBoundsAsync(
                new LocationBounds(west, bounds.South, east, bounds.North),
                cancellationToken);
        }

        var results = await Task.WhenAll(requests);
        return results
            .SelectMany(locations => locations)
            .DistinctBy(location => location.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private async Task<IReadOnlyList<SharedLocation>> GetLocationsForBoundsAsync(
        LocationBounds bounds,
        CancellationToken cancellationToken)
    {
        var requestUri = string.Create(
            CultureInfo.InvariantCulture,
            $"api/locations?west={bounds.West:R}&south={bounds.South:R}&east={bounds.East:R}&north={bounds.North:R}");

        try
        {
            using var response = await _httpClient.GetAsync(requestUri, cancellationToken);
            EnsureSuccessStatusCode(response, "read");

            var locations = await response.Content.ReadFromJsonAsync<List<SharedLocation>>(
                cancellationToken: cancellationToken);
            if (locations is null)
            {
                throw new JsonException("The locations response was empty.");
            }

            _logger.LogInformation(
                "Loaded {LocationCount} public locations for the requested map bounds.",
                locations.Count);
            return locations;
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode is null)
            {
                _logger.LogWarning(ex, "The public locations request failed.");
            }

            throw;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "The public locations response could not be deserialized.");
            throw;
        }
    }

    public async Task<SharedLocation> CreateLocationAsync(
        LocationUpsertRequest location,
        CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthorizedRequestAsync(HttpMethod.Post, "api/locations");
        request.Content = JsonContent.Create(location);
        return await SendLocationMutationAsync(request, "create", cancellationToken);
    }

    public async Task<SharedLocation> UpdateLocationAsync(
        string id,
        LocationUpsertRequest location,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        using var request = await CreateAuthorizedRequestAsync(
            HttpMethod.Put,
            $"api/locations/{Uri.EscapeDataString(id)}");
        request.Content = JsonContent.Create(location);
        return await SendLocationMutationAsync(request, "update", cancellationToken);
    }

    public async Task ArchiveLocationAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        using var request = await CreateAuthorizedRequestAsync(
            HttpMethod.Delete,
            $"api/locations/{Uri.EscapeDataString(id)}");

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            EnsureSuccessStatusCode(response, "archive");
            _logger.LogInformation("Archived shared location {LocationId}.", id);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode is null)
            {
                _logger.LogWarning(ex, "Unable to archive shared location {LocationId}.", id);
            }

            throw;
        }
    }

    private async Task<SharedLocation> SendLocationMutationAsync(
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            EnsureSuccessStatusCode(response, operation);

            var location = await response.Content.ReadFromJsonAsync<SharedLocation>(
                cancellationToken: cancellationToken);
            if (location is null)
            {
                throw new JsonException("The location mutation response was empty.");
            }

            _logger.LogInformation(
                "Completed {LocationOperation} for shared location {LocationId}.",
                operation,
                location.Id);
            return location;
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode is null)
            {
                _logger.LogWarning(ex, "The location {LocationOperation} request failed.", operation);
            }

            throw;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "The location {LocationOperation} response was invalid.", operation);
            throw;
        }
    }

    private async Task<HttpRequestMessage> CreateAuthorizedRequestAsync(
        HttpMethod method,
        string requestUri)
    {
        var accessToken = await _authService.GetValidAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new AuthApiException(
                System.Net.HttpStatusCode.Unauthorized,
                "Sign in with an administrator account to manage locations.");
        }

        var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private static void ValidateBounds(LocationBounds bounds)
    {
        if (!double.IsFinite(bounds.West) ||
            !double.IsFinite(bounds.South) ||
            !double.IsFinite(bounds.East) ||
            !double.IsFinite(bounds.North) ||
            bounds.West < -180 ||
            bounds.West > 180 ||
            bounds.East < -180 ||
            bounds.East > 180 ||
            bounds.South < -90 ||
            bounds.South > 90 ||
            bounds.North < -90 ||
            bounds.North > 90 ||
            bounds.West >= bounds.East ||
            bounds.South >= bounds.North)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Map bounds are invalid.");
        }
    }

    private void EnsureSuccessStatusCode(HttpResponseMessage response, string operation)
    {
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "The locations API {LocationOperation} request returned {StatusCode}.",
                operation,
                response.StatusCode);
        }

        response.EnsureSuccessStatusCode();
    }
}
