using Microsoft.Extensions.Logging;
using UserManagementApp.Models;
using UserManagementApp.Services;

namespace UserManagementApp.Views;

public partial class LocationEditorPage : ContentPage
{
    private readonly ILocationService _locationService;
    private readonly ILogger<LocationEditorPage> _logger;
    private readonly SharedLocation? _location;
    private readonly double _latitude;
    private readonly double _longitude;
    private bool _isSaving;

    public LocationEditorPage(
        ILocationService locationService,
        ILogger<LocationEditorPage> logger,
        double latitude,
        double longitude,
        SharedLocation? location = null)
    {
        InitializeComponent();
        _locationService = locationService;
        _logger = logger;
        _location = location;
        _latitude = location?.Latitude ?? latitude;
        _longitude = location?.Longitude ?? longitude;

        TitleEntry.Text = location?.Title ?? string.Empty;
        DescriptionEditor.Text = location?.Description ?? string.Empty;
        CategoryEntry.Text = location?.Category ?? string.Empty;
        AddressEntry.Text = location?.Address ?? string.Empty;
        BindingContext = new LocationEditorPageViewModel(
            location is null ? "Mark a location" : "Edit location",
            $"Latitude {_latitude:F5}, longitude {_longitude:F5}");
    }

    public SharedLocation? SavedLocation { get; private set; }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        var title = TitleEntry.Text?.Trim() ?? string.Empty;
        var description = DescriptionEditor.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(description))
        {
            ValidationMessage.Text = "Title and description are required.";
            ValidationMessage.IsVisible = true;
            return;
        }

        _isSaving = true;
        SaveButton.IsEnabled = false;
        SavingIndicator.IsVisible = true;
        SavingIndicator.IsRunning = true;
        ValidationMessage.IsVisible = false;

        var request = new LocationUpsertRequest
        {
            Title = title,
            Description = description,
            Category = NormalizeOptionalText(CategoryEntry.Text),
            Address = NormalizeOptionalText(AddressEntry.Text),
            Latitude = _latitude,
            Longitude = _longitude
        };

        try
        {
            SavedLocation = _location is null
                ? await _locationService.CreateLocationAsync(request)
                : await _locationService.UpdateLocationAsync(_location.Id, request);
            await Navigation.PopModalAsync();
        }
        catch (AuthApiException ex)
        {
            _logger.LogWarning(
                "The location mutation was not authorized. Status: {StatusCode}.",
                ex.StatusCode);
            await DisplayAlert(
                "Admin access required",
                "Sign in with an administrator account to manage locations.",
                "OK");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to save the shared location.");
            var message = ex.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                    "Sign in with an administrator account to manage locations.",
                System.Net.HttpStatusCode.BadRequest =>
                    "Check that the title, description, category, address, and coordinates are valid.",
                System.Net.HttpStatusCode.NotFound =>
                    "This location is no longer available.",
                _ => "The location couldn't be saved. Check your connection and try again."
            };
            await DisplayAlert(
                "Save failed",
                message,
                "OK");
        }
        catch (System.Text.Json.JsonException ex)
        {
            _logger.LogError(ex, "The location service returned an invalid mutation response.");
            await DisplayAlert(
                "Save failed",
                "The location service returned an unexpected response.",
                "OK");
        }
        finally
        {
            _isSaving = false;
            SaveButton.IsEnabled = true;
            SavingIndicator.IsRunning = false;
            SavingIndicator.IsVisible = false;
        }
    }

    private async void OnCancelClicked(object? sender, EventArgs e) =>
        await Navigation.PopModalAsync();

    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed class LocationEditorPageViewModel(string pageHeading, string coordinateText)
    {
        public string PageHeading { get; } = pageHeading;

        public string CoordinateText { get; } = coordinateText;
    }
}
