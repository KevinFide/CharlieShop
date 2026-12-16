using System.ComponentModel.DataAnnotations;

namespace CharlieShop.Models
{
    public class CrearClienteViewModel
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100)]
        [Display(Name = "Nombre")]
        public string Nombre { get; set; } = string.Empty;


        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(100)]
        [Display(Name = "Apellido")]
        public string Apellido { get; set; } = string.Empty;


        [StringLength(9, ErrorMessage =
            "La identificación debe contener exactamente 9 dígitos.")]
        [RegularExpression(@"^[0-9]{9}$", ErrorMessage =
            "Ingrese una identificación de 9 dígitos numéricos, sin letras ni guiones.")]
        [Display(Name = "Identificación")]
        public string? Identificacion { get; set; }


        [StringLength(8, ErrorMessage =
            "El teléfono debe contener exactamente 8 dígitos.")]
        [RegularExpression(@"^[0-9]{8}$", ErrorMessage =
            "Ingrese un teléfono de 8 dígitos numéricos, sin letras ni guiones.")]
        [Display(Name = "Teléfono")]
        public string? Telefono { get; set; }


        [EmailAddress(ErrorMessage = "Ingrese un correo electrónico válido.")]
        [StringLength(100)]
        [Display(Name = "Correo electrónico")]
        public string? Email { get; set; }


        [StringLength(200)]
        [Display(Name = "Dirección")]
        public string? Direccion { get; set; }
    }
}