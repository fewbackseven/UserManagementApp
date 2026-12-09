using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using UserManagementApp.Models;
using UserManagementApp.Services;

namespace UserManagementApp.ViewModels;

public sealed class RegisterViewModel : ObservableObject
{
    private readonly IAuthService _authService;
    private readonly ILogger<RegisterViewModel> _logger;
    private string _email = string.Empty;
    private string _userName = string.Empty;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    public RegisterViewModel(IAuthService authService, ILogger<RegisterViewModel> logger)
    {
        _authService = authService;
        _logger = logger;
        RegisterCommand = new AsyncRelayCommand(RegisterAsync, CanRegister);
    }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value);
    }

    public string UserName
    {
        get => _userName;
        set => SetProperty(ref _userName, value);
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
                RegisterCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand RegisterCommand { get; }

    private bool CanRegister() => !IsBusy;

    private async Task RegisterAsync()
    {
        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            var request = new RegisterRequest
            {
                Email = Email.Trim(),
                UserName = UserName.Trim(),
                Password = Password
            };
            var errors = Helpers.ValidationHelper.Validate(request);
            if (errors.Count > 0)
            {
                ErrorMessage = string.Join(Environment.NewLine, errors);
                return;
            }

            await _authService.RegisterAsync(request);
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
            _logger.LogError(ex, "Registration failed unexpectedly.");
            ErrorMessage = "Unable to create the account right now. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
