using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;
using System.Net;
using UserManagementApp.Services;
using UserManagementApp.Views;
using UserManagementApp.ViewModels;


namespace UserManagementApp
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

#if !WINDOWS
            builder.UseMauiMaps();
#endif

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            builder.Services.AddSingleton(new CookieContainer());
            builder.Services.AddSingleton(new HttpClient(new HttpClientHandler
            {
                UseCookies = false
            })
            {
                BaseAddress = ApiConfiguration.BaseAddress,
                Timeout = TimeSpan.FromSeconds(30)
            });

            builder.Services.AddSingleton<AuthPasswordEncryptor>();
            builder.Services.AddSingleton<IAuthSessionStore, SecureAuthSessionStore>();
            builder.Services.AddSingleton<IAuthService, AuthService>();
            builder.Services.AddSingleton<IAlertService, AlertService>();
            builder.Services.AddSingleton<IUserProfileService, UserProfileService>();
            builder.Services.AddSingleton<IUserIdentityService, UserIdentityService>();
            builder.Services.AddSingleton<ILocationService, LocationService>();
            builder.Services.AddTransient<LocationsViewModel>();

            builder.Services.AddSingleton<LoginPage>();
            builder.Services.AddSingleton<HomePage>();
            builder.Services.AddSingleton<RegisterPage>();
            builder.Services.AddSingleton<UserprofilePage>();
            builder.Services.AddSingleton<ProfilePage>();
            builder.Services.AddTransient<LocationsPage>();

            return builder.Build();
        }
    }
}
