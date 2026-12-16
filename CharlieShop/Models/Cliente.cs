using System.ComponentModel.DataAnnotations;

namespace CharlieShop.Models
{
    public class Cliente
    {
        public int IdCliente { get; set; }

        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
        public string? CodigoCliente { get; set; }


        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100)]
        public string Nombre { get; set; } = string.Empty;


        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(100)]
        public string Apellido { get; set; } = string.Empty;


        [StringLength(9, ErrorMessage =
            "La identificación debe contener exactamente 9 dígitos.")]
        [RegularExpression(@"^[0-9]{9}$", ErrorMessage =
            "La identificación debe contener exactamente 9 dígitos numéricos.")]
        [Display(Name = "Identificación")]
        public string? Identificacion { get; set; }


        [StringLength(8, ErrorMessage =
            "El teléfono debe contener exactamente 8 dígitos.")]
        [RegularExpression(@"^[0-9]{8}$", ErrorMessage =
            "El teléfono debe contener exactamente 8 dígitos numéricos.")]
        [Display(Name = "Teléfono")]
        public string? Telefono { get; set; }


        [EmailAddress(ErrorMessage =
            "Ingrese un correo electrónico válido.")]
        [StringLength(150)]
        public string? Email { get; set; }


        [StringLength(200)]
        public string? Direccion { get; set; }


        public DateTime FechaRegistro { get; set; }


        public bool Estado { get; set; } = true;


        public decimal SaldoPendiente { get; set; }
    }
}