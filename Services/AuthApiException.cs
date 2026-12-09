using System.Net;

namespace UserManagementApp.Services;

public sealed class AuthApiException : Exception
{
    public AuthApiException(HttpStatusCode statusCode, string userMessage)
        : base(userMessage)
    {
        StatusCode = statusCode;
        UserMessage = userMessage;
    }

    public HttpStatusCode StatusCode { get; }

    public string UserMessage { get; }
}
