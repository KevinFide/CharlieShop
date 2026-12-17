using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CharlieShop.Services.Chatbot_Analytics
{
    public sealed class AnaliticaIntentService
    {
        public AnaliticaIntent? Detectar(string mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
                return null;

            string texto = Normalizar(mensaje);

            // Las preguntas por colaborador/persona deben llegar al enrutador
            // principal para utilizar ventas_por_colaborador o ventas_colaborador.
            // Evita que "ingresos" + "cuantas ventas" se confunda con ventas_periodo.
            bool preguntaPorColaborador = Regex.IsMatch(
                texto,
                @"\b(colaboradores?|empleados?|trabajadores?|personal|vendedor(?:es)?|quien|quienes)\b"
            ) || Regex.IsMatch(
                texto,
                @"\b(por colaborador|por empleado|cada vendedor|cada persona|ha generado|genero mas ingresos)\b"
            );

            if (preguntaPorColaborador)
                return null;

            var (inicio, fin, descripcion) = ResolverPeriodo(texto);

            int limite = 10;
            var matchLimite = Regex.Match(texto, @"\b(top|primeros?|ultimos?)\s+(\d{1,2})\b");
            if (matchLimite.Success && int.TryParse(matchLimite.Groups[2].Value, out int n))
                limite = Math.Clamp(n, 1, 100);

            string? consulta = null;

            // La frase "productos más vendidos" se evalúa antes que las consultas de catálogo.
            if (Regex.IsMatch(texto, @"\b(productos?|articulos?)\b") &&
                Regex.IsMatch(texto, @"\b(mas vendidos?|mas vendidas?|vendidos?|vendidas?)\b"))
                consulta = "productos_mas_vendidos";
            else if (Regex.IsMatch(texto, @"\b(menor rotacion|menos vendidos?|menos vendidas?|no se venden|poca rotacion)\b"))
                consulta = "productos_menor_rotacion";
            else if (Regex.IsMatch(texto, @"\b(mas caros?|mas caras?|mayor precio|precio mas alto)\b"))
                consulta = "producto_mas_caro";
            else if (Regex.IsMatch(texto, @"\b(mas baratos?|mas baratas?|menor precio|precio mas bajo)\b"))
                consulta = "producto_mas_barato";
            else if (Regex.IsMatch(texto, @"\b(saldo pendiente|saldos pendientes|dinero pendiente|cuanto deben|cuanto nos deben|pendiente de cobro)\b"))
                consulta = "saldo_pendiente";
            else if (Regex.IsMatch(texto, @"\b(clientes?|compradores?)\b") &&
                     Regex.IsMatch(texto, @"\b(mas compras|compran mas|mayores compradores|que mas compran)\b"))
                consulta = "clientes_mas_compras";
            else if (Regex.IsMatch(texto, @"\b(ventas?|vendimos|vendido|ingresos)\b") &&
                     Regex.IsMatch(texto, @"\b(por mes|mensuales|cada mes|mes a mes)\b"))
                consulta = "ventas_por_mes";
            else if (Regex.IsMatch(texto, @"\b(ventas?|vendimos|vendido|ingresos)\b") &&
                     Regex.IsMatch(texto, @"\b(cuanto|total|resumen|cantidad|numero|cuantas|cuantos)\b"))
                consulta = "ventas_periodo";

            if (consulta == null)
                return null;

            // Las consultas temporales necesitan un intervalo inequívoco.
            // Si no se indicó, las consultas de ventas/clientes/productos vendidos consultan todo el historial.
            if (consulta == "productos_menor_rotacion" && inicio == null)
            {
                fin = DateTime.Today;
                inicio = fin.Value.AddDays(-89);
                descripcion = "Últimos 90 días";
            }

            return new AnaliticaIntent(
                consulta,
                inicio,
                fin,
                limite,
                descripcion ?? "Todo el historial");
        }

        private static string Normalizar(string texto)
        {
            string descompuesto = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            return new string(descompuesto
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray()).Normalize(NormalizationForm.FormC);
        }

        private static (DateTime? Inicio, DateTime? Fin, string? Descripcion) ResolverPeriodo(string texto)
        {
            DateTime hoy = DateTime.Today;

            if (texto.Contains("mes pasado") || texto.Contains("mes anterior"))
            {
                DateTime inicio = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-1);
                return (inicio, inicio.AddMonths(1).AddDays(-1), "Mes pasado");
            }

            if (texto.Contains("este mes") || texto.Contains("mes actual") || texto.Contains("en lo que va del mes"))
                return (new DateTime(hoy.Year, hoy.Month, 1), hoy, "Este mes");

            if (texto.Contains("ano pasado") || texto.Contains("ano anterior"))
                return (new DateTime(hoy.Year - 1, 1, 1), new DateTime(hoy.Year - 1, 12, 31), "Año pasado");

            if (texto.Contains("este ano") || texto.Contains("ano actual") || texto.Contains("en lo que va del ano"))
                return (new DateTime(hoy.Year, 1, 1), hoy, "Este año");

            if (texto.Contains("ayer"))
                return (hoy.AddDays(-1), hoy.AddDays(-1), "Ayer");

            if (Regex.IsMatch(texto, @"\bhoy\b"))
                return (hoy, hoy, "Hoy");

            Match ultimos = Regex.Match(texto, @"ultimos?\s+(\d{1,3})\s+dias?");
            if (ultimos.Success && int.TryParse(ultimos.Groups[1].Value, out int dias))
            {
                dias = Math.Clamp(dias, 1, 366);
                return (hoy.AddDays(-(dias - 1)), hoy, $"Últimos {dias} días");
            }

            return (null, null, null);
        }
    }

    public sealed record AnaliticaIntent(
        string Consulta,
        DateTime? FechaInicio,
        DateTime? FechaFin,
        int Limite,
        string Periodo);
}
