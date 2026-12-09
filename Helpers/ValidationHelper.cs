using System.ComponentModel.DataAnnotations;

namespace UserManagementApp.Helpers
{
    public static class ValidationHelper
    {
        public static List<string> Validate(object model)
        {
            var errors = new List<string>();

            // Built-in attribute validation
            var context = new ValidationContext(model);
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(model, context, results, true);
            errors.AddRange(results.Select(r => r.ErrorMessage ?? "Unknown error"));

            return errors;
        }
    }
}
