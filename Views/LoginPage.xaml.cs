using Microsoft.Extensions.Logging;
using UserManagementApp.Services;
using UserManagementApp.ViewModels;

namespace UserManagementApp.Views;

public partial class LoginPage : ContentPage
{
    public LoginPage(IAuthService authService, ILogger<LoginViewModel> logger)
    {
        InitializeComponent();
        BindingContext = new LoginViewModel(authService, logger);
    }
}
