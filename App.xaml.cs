using Microsoft.Extensions.Logging;
using UserManagementApp.Services;

namespace UserManagementApp
{
    public partial class App : Application
    {
        private readonly IAuthService _authService;
        private readonly ILogger<App> _logger;

        public App(IAuthService authService, ILogger<App> logger)
        {
            InitializeComponent();
            _authService = authService;
            _logger = logger;
        }


        protected override Window CreateWindow(IActivationState activationState)
        {
            var shell = new AppShell();
            var window = new Window(shell);
            _ = InitializeAppAsync(shell);
            return window;
        }

        private async Task InitializeAppAsync(AppShell shell)
        {
            try
            {
                var accessToken = await _authService.GetValidAccessTokenAsync();
                var destination = accessToken is null ? "///LocationsPage" : "///HomePage";
                await shell.GoToAsync(destination, true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unable to restore the saved authentication session.");
                await MainThread.InvokeOnMainThreadAsync(() =>
                    shell.DisplayAlert(
                        "Sign-in unavailable",
                        "The saved session could not be restored. Please try signing in again.",
                        "OK"));
                await shell.GoToAsync("///LocationsPage", true);
            }
        }
    }
}