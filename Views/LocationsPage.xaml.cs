using System.ComponentModel;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;
using UserManagementApp.Services;
using UserManagementApp.ViewModels;
#if !WINDOWS
using GeoLocation = Microsoft.Maui.Devices.Sensors.Location;
using NativeMap = Microsoft.Maui.Controls.Maps.Map;
#endif

namespace UserManagementApp.Views;

public partial class LocationsPage : ContentPage
{
    private static readonly LocationBounds InitialBounds = new(-175, -85, 175, 85);

    private readonly LocationsViewModel _viewModel;
    private readonly ILocationService _locationService;
    private readonly ILoggerFactory _loggerFactory;
#if !WINDOWS
    private readonly NativeMap _map;
    private CancellationTokenSource? _viewportRefresh;
#endif

    public LocationsPage(
        LocationsViewModel viewModel,
        ILocationService locationService,
        ILoggerFactory loggerFactory)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _locationService = locationService;
        _loggerFactory = loggerFactory;
        BindingContext = viewModel;

#if !WINDOWS
        _map = new NativeMap(new Microsoft.Maui.Controls.Maps.MapSpan(
            new GeoLocation(0, 0),
            170,
            350));
        MapHost.Children.Add(_map);
        _map.MapClicked += OnMapClicked;
        _map.PropertyChanged += OnMapPropertyChanged;
#else
        MapHost.Children.Add(new Label
        {
            Text = "The shared locations map is available on Android and Apple platforms in this version.",
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Colors.Gray,
            Margin = 24
        });
#endif
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var identityTask = _viewModel.LoadCurrentUserAsync();
        await _viewModel.LoadLocationsAsync(InitialBounds);
#if !WINDOWS
        SyncPins();
#endif
        await identityTask;
    }

    protected override void OnDisappearing()
    {
#if !WINDOWS
        _viewportRefresh?.Cancel();
        _viewportRefresh?.Dispose();
        _viewportRefresh = null;
#endif
        base.OnDisappearing();
    }

    private void OnAddLocationClicked(object? sender, EventArgs e)
    {
        if (_viewModel.IsAdmin)
        {
            _viewModel.IsAddingLocation = true;
        }
    }

    private void OnCancelPlacementClicked(object? sender, EventArgs e) =>
        _viewModel.IsAddingLocation = false;

    private async void OnRefreshClicked(object? sender, EventArgs e)
    {
#if !WINDOWS
        await RefreshVisibleLocationsAsync();
#else
        await _viewModel.LoadLocationsAsync(InitialBounds);
#endif
    }

    private async void OnSignInClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("///LoginPage");

    private async void OnRegisterClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("///RegisterPage");

#if !WINDOWS
    private async void OnMapClicked(object? sender, Microsoft.Maui.Controls.Maps.MapClickedEventArgs e)
    {
        if (!_viewModel.IsAdmin || !_viewModel.IsAddingLocation)
        {
            return;
        }

        _viewModel.IsAddingLocation = false;
        await OpenLocationEditorAsync(e.Location.Latitude, e.Location.Longitude);
    }

    private async void OnMapPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NativeMap.VisibleRegion) || _map.VisibleRegion is null)
        {
            return;
        }

        var previousRefresh = _viewportRefresh;
        var currentRefresh = new CancellationTokenSource();
        _viewportRefresh = currentRefresh;
        var cancellationToken = currentRefresh.Token;
        previousRefresh?.Cancel();
        previousRefresh?.Dispose();

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);
            await _viewModel.LoadLocationsAsync(GetBounds(_map.VisibleRegion), cancellationToken);
            SyncPins();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_viewportRefresh, currentRefresh))
            {
                _viewportRefresh = null;
            }

            currentRefresh.Dispose();
        }
    }

    private void SyncPins()
    {
        _map.Pins.Clear();
        foreach (var location in _viewModel.Locations)
        {
            var pin = new Microsoft.Maui.Controls.Maps.Pin
            {
                Label = location.Title,
                Address = location.Address ?? location.Category ?? string.Empty,
                Location = new GeoLocation(location.Latitude, location.Longitude)
            };
            pin.MarkerClicked += async (_, args) =>
            {
                args.HideInfoWindow = true;
                await ShowLocationDetailsAsync(location);
            };
            _map.Pins.Add(pin);
        }
    }

    private async Task ShowLocationDetailsAsync(SharedLocation location)
    {
        var details = new List<string>
        {
            location.Description
        };
        if (!string.IsNullOrWhiteSpace(location.Category))
        {
            details.Add($"Category: {location.Category}");
        }

        if (!string.IsNullOrWhiteSpace(location.Address))
        {
            details.Add($"Address: {location.Address}");
        }

        await DisplayAlert(location.Title, string.Join(Environment.NewLine + Environment.NewLine, details), "Close");
        if (!_viewModel.IsAdmin)
        {
            return;
        }

        var action = await DisplayActionSheet(location.Title, "Cancel", "Archive", "Edit");
        if (action == "Edit")
        {
            await OpenLocationEditorAsync(location.Latitude, location.Longitude, location);
        }
        else if (action == "Archive")
        {
            await ArchiveLocationAsync(location);
        }
    }

    private async Task OpenLocationEditorAsync(
        double latitude,
        double longitude,
        SharedLocation? location = null)
    {
        var editor = new LocationEditorPage(
            _locationService,
            _loggerFactory.CreateLogger<LocationEditorPage>(),
            latitude,
            longitude,
            location);
        await Navigation.PushModalAsync(editor);

        if (editor.SavedLocation is not null)
        {
            await RefreshVisibleLocationsAsync();
        }
    }

    private async Task ArchiveLocationAsync(SharedLocation location)
    {
        var confirmed = await DisplayAlert(
            "Archive location",
            $"Archive \"{location.Title}\"? It will no longer be visible to users.",
            "Archive",
            "Cancel");
        if (!confirmed)
        {
            return;
        }

        await _viewModel.ArchiveLocationAsync(location.Id);
        if (_viewModel.HasError)
        {
            await DisplayAlert(
                "Archive failed",
                _viewModel.ErrorMessage ?? "The location couldn't be archived.",
                "OK");
        }

        SyncPins();
    }

    private async Task RefreshVisibleLocationsAsync()
    {
        var bounds = _map.VisibleRegion is null ? InitialBounds : GetBounds(_map.VisibleRegion);
        await _viewModel.LoadLocationsAsync(bounds);
        SyncPins();
    }

    private static LocationBounds GetBounds(Microsoft.Maui.Controls.Maps.MapSpan region)
    {
        var center = region.Center;
        var halfLatitude = region.LatitudeDegrees / 2;
        var halfLongitude = region.LongitudeDegrees / 2;
        var south = Math.Max(-89.9, center.Latitude - halfLatitude);
        var north = Math.Min(89.9, center.Latitude + halfLatitude);
        var west = Math.Max(-179.9, center.Longitude - halfLongitude);
        var east = Math.Min(179.9, center.Longitude + halfLongitude);

        if (west >= east || south >= north)
        {
            return InitialBounds;
        }

        return new LocationBounds(west, south, east, north);
    }
#endif
}
