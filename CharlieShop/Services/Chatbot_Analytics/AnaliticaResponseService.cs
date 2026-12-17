using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CharlieShop.Services.Chatbot_Analytics
{
    public sealed class AnaliticaResponseService
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-CR");

        public string Formatear(
            AnaliticaIntent intent,
            IReadOnlyList<Dictionary<string, object?>> filas)
        {
            if (filas == null || filas.Count == 0)
                return "No encontré registros que coincidan con esa consulta.";

            var primera = filas[0];

            switch (intent.Consulta)
            {
                case "producto_mas_caro":
                case "producto_mas_barato":
                    return $"El producto {(intent.Consulta == "producto_mas_caro" ? "activo más caro" : "activo más barato")} es {Texto(primera, "Producto")}, con un precio de {Moneda(Valor(primera, "Precio"))}.";

                case "ventas_periodo":
                    return $"En {intent.Periodo.ToLowerInvariant()} se registraron {Entero(Valor(primera, "CantidadVentas"))} ventas finalizadas, por un total de {Moneda(Valor(primera, "TotalVendido"))}. El promedio por venta fue de {Moneda(Valor(primera, "PromedioVenta"))}.";

                case "saldo_pendiente":
                    return $"Actualmente hay {Entero(Valor(primera, "CantidadCuentas"))} cuentas con saldo pendiente, por un total de {Moneda(Valor(primera, "SaldoPendiente"))}.";

                case "productos_mas_vendidos":
                    return ListaProductos(filas, "UnidadesVendidas", intent.Periodo, "más vendidos");

                case "productos_menor_rotacion":
                    return ListaProductos(filas, "UnidadesVendidas", intent.Periodo, "con menor rotación");

                case "clientes_mas_compras":
                    return ListaClientes(filas, intent.Periodo);

                case "ventas_por_mes":
                    return ListaVentasMes(filas);

                default:
                    return TablaSimple(filas);
            }
        }

        private static string ListaProductos(
            IReadOnlyList<Dictionary<string, object?>> filas,
            string campo,
            string periodo,
            string titulo)
        {
            var sb = new StringBuilder($"Estos son los productos {titulo} ({periodo.ToLowerInvariant()}):");
            int posicion = 1;

            foreach (var fila in filas)
                sb.AppendLine().Append($"{posicion++}. {Texto(fila, "Producto")}: {Entero(Valor(fila, campo))} unidades.");

            return sb.ToString();
        }

        private static string ListaClientes(
            IReadOnlyList<Dictionary<string, object?>> filas,
            string periodo)
        {
            var sb = new StringBuilder($"Clientes con más compras ({periodo.ToLowerInvariant()}):");
            int posicion = 1;

            foreach (var fila in filas)
                sb.AppendLine().Append($"{posicion++}. {Texto(fila, "Cliente")}: {Entero(Valor(fila, "CantidadCompras"))} compras, total {Moneda(Valor(fila, "TotalComprado"))}.");

            return sb.ToString();
        }

        private static string ListaVentasMes(IReadOnlyList<Dictionary<string, object?>> filas)
        {
            var sb = new StringBuilder("Ventas finalizadas por mes:");
            foreach (var fila in filas)
            {
                string mes = Convert.ToDateTime(Valor(fila, "Mes"), Cultura).ToString("MMMM yyyy", Cultura);
                sb.AppendLine().Append($"- {mes}: {Entero(Valor(fila, "CantidadVentas"))} ventas, {Moneda(Valor(fila, "TotalVendido"))}.");
            }
            return sb.ToString();
        }

        private static string TablaSimple(IReadOnlyList<Dictionary<string, object?>> filas)
        {
            var sb = new StringBuilder();
            foreach (var fila in filas.Take(10))
            {
                sb.AppendLine(string.Join(" | ", fila.Select(x => $"{x.Key}: {Convert.ToString(x.Value, Cultura)}")));
            }
            return sb.ToString().Trim();
        }

        private static object? Valor(Dictionary<string, object?> fila, string clave) =>
            fila.FirstOrDefault(x => string.Equals(x.Key, clave, StringComparison.OrdinalIgnoreCase)).Value;

        private static string Texto(Dictionary<string, object?> fila, string clave) =>
            Convert.ToString(Valor(fila, clave), Cultura) ?? "Sin dato";

        private static string Moneda(object? valor)
        {
            decimal numero = Convert.ToDecimal(valor ?? 0, Cultura);
            return numero.ToString("C2", Cultura);
        }

        private static string Entero(object? valor) =>
            Convert.ToDecimal(valor ?? 0, Cultura).ToString("N0", Cultura);
    }
}
