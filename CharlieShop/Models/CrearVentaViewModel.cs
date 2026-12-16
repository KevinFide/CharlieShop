using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace CharlieShop.Models
{
    public class CrearVentaViewModel : IValidatableObject
    {
        public int? IdCliente { get; set; }

        // Indica si la venta corresponde a una venta de mostrador.
        public bool VentaMostrador { get; set; } = false;

        [Required(ErrorMessage = "Seleccione una forma de pago.")]
        public string FormaPago { get; set; } = "CONTADO";

        [Range(
            0,
            100,
            ErrorMessage = "El descuento debe estar entre 0 y 100 %."
        )]
        public decimal DescuentoPorcentaje { get; set; } = 0;

        [Required(ErrorMessage = "Debe agregar productos a la venta.")]
        public string ProductosJson { get; set; } = "[]";

        public List<DetalleVentaViewModel> Productos { get; set; }
            = new();

        public DateTime? FechaVencimiento { get; set; }

        public decimal Subtotal =>
            Math.Round(Productos.Sum(p => p.Subtotal), 2);

        public decimal Descuento =>
            Math.Round(Subtotal * DescuentoPorcentaje / 100, 2);

        public decimal BaseImponible =>
            Math.Max(0, Subtotal - Descuento);

        public decimal Impuesto =>
            Math.Round(BaseImponible * 0.13m, 2);

        public decimal Total =>
            Math.Round(BaseImponible + Impuesto, 2);

        public int? IdVentaRegistrada { get; set; }

        public string? Mensaje { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (FormaPago != "CONTADO" &&
                FormaPago != "CREDITO")
            {
                yield return new ValidationResult(
                    "Seleccione una forma de pago válida.",
                    new[] { nameof(FormaPago) }
                );
            }

            // Las ventas de mostrador únicamente pueden ser de contado.
            if (VentaMostrador && FormaPago != "CONTADO")
            {
                yield return new ValidationResult(
                    "Las ventas de mostrador únicamente pueden realizarse de contado.",
                    new[] { nameof(VentaMostrador) }
                );
            }

            // Las ventas normales requieren un cliente registrado.
            if (!VentaMostrador &&
                (!IdCliente.HasValue || IdCliente.Value <= 0))
            {
                yield return new ValidationResult(
                    "Seleccione un cliente para la venta.",
                    new[] { nameof(IdCliente) }
                );
            }

            // Una venta de mostrador no debe recibir un cliente manual.
            if (VentaMostrador && IdCliente.HasValue)
            {
                yield return new ValidationResult(
                    "No debe seleccionar un cliente para una venta de mostrador.",
                    new[] { nameof(IdCliente) }
                );
            }

            // Validaciones para ventas a crédito.
            if (FormaPago == "CREDITO")
            {
                if (!FechaVencimiento.HasValue)
                {
                    yield return new ValidationResult(
                        "Debe establecer la fecha de vencimiento del crédito.",
                        new[] { nameof(FechaVencimiento) }
                    );
                }
                else if (FechaVencimiento.Value.Date < DateTime.Today)
                {
                    yield return new ValidationResult(
                        "La fecha de vencimiento no puede ser anterior a la fecha actual.",
                        new[] { nameof(FechaVencimiento) }
                    );
                }
            }
            else if (FormaPago == "CONTADO" &&
                     FechaVencimiento.HasValue)
            {
                yield return new ValidationResult(
                    "Las ventas de contado no deben tener fecha de vencimiento.",
                    new[] { nameof(FechaVencimiento) }
                );
            }
        }
    }
}