using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace UserManagementApp.Models
{
    public class RegisterRequest
    {

        [JsonPropertyName("email")]
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email format")]
        [StringLength(254, ErrorMessage = "Email must be 254 characters or fewer")]
        public string? Email { get; set; }

        [JsonPropertyName("userName")]
        [Required(ErrorMessage = "Username is required")]
        [StringLength(50, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 50 characters")]
        [RegularExpression("^[A-Za-z0-9._-]+$", ErrorMessage = "Username can contain only letters, numbers, periods, underscores, and hyphens")]
        public string? UserName { get; set; }

        [JsonPropertyName("password")]
        [Required(ErrorMessage = "Password is required")]
        [StringLength(128, MinimumLength = 12, ErrorMessage = "Password must be between 12 and 128 characters")]
        public string? Password { get; set; }

    }
}