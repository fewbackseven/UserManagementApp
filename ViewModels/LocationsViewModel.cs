using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;
using UserManagementApp.Services;

namespace UserManagementApp.ViewModels;

public sealed class LocationsViewModel : INotifyPropertyChanged
{
    private readonly ILocationService _locationService;
    private readonly IUserIdentityService _identityService;
    private readonly ILogger<LocationsViewModel> _logger;
    private bool _isLoading;
    private bool _isAuthenticated;
    private bool _isAdmin;
    private bool _isAddingLocation;
    private string? _errorMessage;
    private long _loadSequence;

    public LocationsViewModel(
        ILocationService locationService,
        IUserIdentityService identityService,
        ILogger<LocationsViewModel> logger)
    {
        _locationService = locationService;
        _identityService = identityService;
        _logger = logger;
    }

    public ObservableCollection<SharedLocation> Locations { get; } = new();

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public bool IsAuthenticated
    {
        get => _isAuthenticated;
        private set
        {
            if (SetProperty(ref _isAuthenticated, value))
            {
                OnPropertyChanged(nameof(ShowAuthenticationActions));
            }
        }
    }

    public bool IsAdmin
    {
        get => _isAdmin;
        private set => SetProperty(ref _isAdmin, value);
    }

    public bool IsAddingLocation
    {
        get => _isAddingLocation;
        set => SetProperty(ref _isAddingLocation, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    public bool HasLocations => Locations.Count > 0;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool ShowEmptyState => !IsLoading && !HasLocations && !HasError;

    public bool ShowAuthenticationActions => !IsAuthenticated;

    public async Task LoadCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var user = await _identityService.GetCurrentUserAsync(cancellationToken);
            IsAuthenticated = user is not null;
            IsAdmin = user?.Roles?.Any(role =>
                string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase)) == true;
        }
        catch (AuthApiException ex)
        {
            _logger.LogWarning(
                "Unable to verify the current user role; admin controls remain unavailable. Status: {StatusCode}.",
                ex.StatusCode);
            IsAuthenticated = false;
            IsAdmin = false;
        }
    }

    public async Task LoadLocationsAsync(
        LocationBounds bounds,
        CancellationToken cancellationToken = default)
    {
        var loadSequence = Interlocked.Increment(ref _loadSequence);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var locations = await _locationService.GetLocationsAsync(bounds, cancellationToken);
            if (loadSequence != Volatile.Read(ref _loadSequence))
            {
                return;
            }

            Locations.Clear();
            foreach (var location in locations)
            {
                Locations.Add(location);
            }

            OnPropertyChanged(nameof(HasLocations));
            OnPropertyChanged(nameof(ShowEmptyState));
        }
        catch (HttpRequestException ex)
        {
            if (loadSequence == Volatile.Read(ref _loadSequence))
            {
                ErrorMessage = ex.StatusCode switch
                {
                    System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                        "You don't have permission to load these locations.",
                    _ => "Locations couldn't be loaded. Check your connection and try again."
                };
            }
        }
        catch (JsonException)
        {
            if (loadSequence == Volatile.Read(ref _loadSequence))
            {
                ErrorMessage = "The locations service returned an unexpected response.";
            }
        }
        finally
        {
            if (loadSequence == Volatile.Read(ref _loadSequence))
            {
                IsLoading = false;
            }
        }
    }

    public async Task ArchiveLocationAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        ErrorMessage = null;
        try
        {
            await _locationService.ArchiveLocationAsync(id, cancellationToken);
            var existing = Locations.FirstOrDefault(location =>
                string.Equals(location.Id, id, StringComparison.Ordinal));
            if (existing is not null)
            {
                Locations.Remove(existing);
                OnPropertyChanged(nameof(HasLocations));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
        catch (HttpRequestException ex)
        {
            ErrorMessage = ex.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                    "Sign in with an administrator account to manage locations.",
                System.Net.HttpStatusCode.NotFound =>
                    "This location is no longer available.",
                _ => "The location couldn't be archived. Please try again."
            };
        }
        catch (AuthApiException ex)
        {
            _logger.LogWarning(
                "Location archive was not authorized. Status: {StatusCode}.",
                ex.StatusCode);
            ErrorMessage = "Sign in with an administrator account to manage locations.";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetProperty<T>(
        ref T backingField,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(backingField, value))
        {
            return false;
        }

        backingField = value;
        OnPropertyChanged(propertyName);
        if (propertyName == nameof(IsLoading))
        {
            OnPropertyChanged(nameof(ShowEmptyState));
        }
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
