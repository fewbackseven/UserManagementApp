using Microsoft.Extensions.Logging;
using UserManagementApp.Services;
using UserManagementApp.ViewModels;

namespace UserManagementApp.Views
{
    public partial class RegisterPage : ContentPage
    {

        public RegisterPage(IAuthService authService, ILogger<RegisterViewModel> logger)
        {
            InitializeComponent();
            BindingContext = new RegisterViewModel(authService, logger);
        }

    }
}