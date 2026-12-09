using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;
using UserManagementApp.Services;

namespace UserManagementApp.ViewModels;

public sealed class LoginViewModel : ObservableObject
{
    private readonly IAuthService _authService;
    private readonly ILogger<LoginViewModel> _logger;
    private string _email = string.Empty;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    public LoginViewModel(IAuthService authService, ILogger<LoginViewModel> logger)
    {
        _authService = authService;
        _logger = logger;
        LoginCommand = new AsyncRelayCommand(LoginAsync, CanLogin);
        NavigateToRegisterCommand = new Command(
            async () => await Shell.Current.GoToAsync("///RegisterPage"));
    }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                LoginCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand LoginCommand { get; }

    public Command NavigateToRegisterCommand { get; }

    private bool CanLogin() => !IsBusy;

    private async Task LoginAsync()
    {
        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            var request = new LoginRequest
            {
                Email = Email.Trim(),
                Password = Password
            };
            var errors = Helpers.ValidationHelper.Validate(request);
            if (errors.Count > 0)
            {
                ErrorMessage = string.Join(Environment.NewLine, errors);
                return;
            }

            await _authService.LoginAsync(request);
            await Shell.Current.GoToAsync("//HomePage");
        }
        catch (AuthApiException ex)
        {
            ErrorMessage = ex.UserMessage;
        }
        catch (AuthPasswordEncryptionException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (HttpRequestException)
        {
            ErrorMessage = "Unable to connect to the authentication service. Check your connection and try again.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Login failed unexpectedly.");
            ErrorMessage = "Unable to sign in right now. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
