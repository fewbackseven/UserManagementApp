using System.Security.Cryptography;
using System.Text;

namespace UserManagementApp.Services;

public sealed class AuthPasswordEncryptor
{
    public string Encrypt(string password, string publicKeyPem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPem);

        using var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(publicKeyPem);
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            throw new AuthPasswordEncryptionException("The API public key is invalid.", ex);
        }

        if (rsa.KeySize < 2048)
        {
            throw new CryptographicException("The API public key is below the minimum supported size.");
        }

        var plaintext = Encoding.UTF8.GetBytes(password);
        try
        {
            var maximumPlaintextBytes = (rsa.KeySize / 8) - 2 - (2 * 32);
            if (plaintext.Length > maximumPlaintextBytes)
            {
                throw new AuthPasswordEncryptionException(
                    "The password is too long to securely send to the API.");
            }

            var ciphertext = rsa.Encrypt(plaintext, RSAEncryptionPadding.OaepSHA256);
            return Convert.ToBase64String(ciphertext);
        }
        catch (CryptographicException ex)
        {
            throw new AuthPasswordEncryptionException(
                "The API public key could not encrypt the password.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}

public sealed class AuthPasswordEncryptionException : Exception
{
    public AuthPasswordEncryptionException(string message)
        : base(message)
    {
    }

    public AuthPasswordEncryptionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
