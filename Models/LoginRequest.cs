using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace UserManagementApp.Models
{
    public class LoginRequest
    {
        [JsonPropertyName("email")]
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email format")]       
        [StringLength(254, ErrorMessage = "Email must be 254 characters or fewer")]
        public string? Email { get; set; }

        [JsonPropertyName("password")]
        [Required(ErrorMessage = "Password is required")]
        [StringLength(128, ErrorMessage = "Password must be 128 characters or fewer")]
        public string? Password { get; set; }

    }
}
