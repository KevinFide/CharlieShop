using System.ComponentModel.DataAnnotations;

namespace CharlieShop.Models
{
    public class ResetPasswordViewModel
    {
        [Required]
        public string Token { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(100)]
        public string Email { get; set; } = string.Empty;

        [Required, MinLength(10), MaxLength(128), DataType(DataType.Password)]
        public string Contrasena { get; set; } = string.Empty;

        [Required, Compare(nameof(Contrasena)), DataType(DataType.Password)]
        public string ConfirmarContrasena { get; set; } = string.Empty;
    }
}
