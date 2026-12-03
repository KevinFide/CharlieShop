
using System.Text.RegularExpressions;

namespace CharlieShop.Services
{
    public class SqlQueryValidator
    {
        private static readonly HashSet<string> TablasPermitidas =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "producto",
                "inventario",
                "movimiento_inventario",
                "venta",
                "detalle_venta",
                "cliente",
                "cuenta_por_cobrar",
                "pago",
                "usuario",
                "rol",
                "notificacion",
                "respaldo"
            };

        private static readonly HashSet<string> PalabrasProhibidas =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "INSERT",
                "UPDATE",
                "DELETE",
                "DROP",
                "ALTER",
                "TRUNCATE",
                "CREATE",
                "REPLACE",
                "GRANT",
                "REVOKE",
                "EXEC",
                "EXECUTE",
                "CALL",
                "COPY",
                "DO",
                "VACUUM",
                "ANALYZE",
                "REFRESH",
                "MERGE",
                "INTO",
                "LOCK",
                "SET",
                "RESET",
                "COMMIT",
                "ROLLBACK",
                "BEGIN",
                "SAVEPOINT",
                "RELEASE",
                "LISTEN",
                "NOTIFY",
                "UNLISTEN"
            };

        public ResultadoValidacionSql Validar(string? consulta)
        {
            if (string.IsNullOrWhiteSpace(consulta))
                return Rechazar("La consulta SQL está vacía.");

            consulta = consulta.Trim();

            if (consulta.Length > 10000)
                return Rechazar("La consulta supera el tamaño permitido.");

            // No se permiten comentarios SQL.
            if (consulta.Contains("--") ||
                consulta.Contains("/*") ||
                consulta.Contains("*/"))
            {
                return Rechazar("No se permiten comentarios SQL.");
            }

            // Se permiten únicamente SELECT simples.
            if (!Regex.IsMatch(
                consulta,
                @"^\s*SELECT\b",
                RegexOptions.IgnoreCase))
            {
                return Rechazar("Solo se permiten consultas SELECT.");
            }

            // Se permite un único punto y coma al final.
            string sinPuntoYComa = consulta.TrimEnd();

            if (sinPuntoYComa.EndsWith(";"))
                sinPuntoYComa = sinPuntoYComa[..^1];

            if (sinPuntoYComa.Contains(";"))
                return Rechazar("No se permiten múltiples instrucciones SQL.");

            // Se rechazan construcciones que esta primera versión
            // no está preparada para validar de forma segura.
            string[] construccionesNoPermitidas =
            {
                "WITH",
                "UNION",
                "INTERSECT",
                "EXCEPT",
                "INTO",
                "FOR UPDATE",
                "FOR SHARE",
                "FOR NO KEY UPDATE",
                "FOR KEY SHARE"
            };

            foreach (var palabra in construccionesNoPermitidas)
            {
                if (Regex.IsMatch(
                    sinPuntoYComa,
                    $@"\b{Regex.Escape(palabra)}\b",
                    RegexOptions.IgnoreCase))
                {
                    return Rechazar(
                        $"La construcción SQL '{palabra}' no está permitida."
                    );
                }
            }

            // Se eliminan los literales de texto antes de buscar
            // palabras prohibidas para evitar falsos positivos.
            string consultaSinCadenas = Regex.Replace(
                sinPuntoYComa,
                @"'(?:''|[^'])*'",
                "''"
            );

            // Se rechazan funciones de PostgreSQL que pueden acceder
            // al sistema, ejecutar comandos o revelar información.
            string[] funcionesProhibidas =
            {
                "pg_read_file",
                "pg_read_binary_file",
                "pg_ls_dir",
                "pg_sleep",
                "pg_terminate_backend",
                "pg_cancel_backend",
                "pg_reload_conf",
                "lo_import",
                "lo_export",
                "dblink",
                "dblink_exec",
                "set_config",
                "current_setting"
            };

            foreach (var funcion in funcionesProhibidas)
            {
                if (Regex.IsMatch(
                    consultaSinCadenas,
                    $@"\b{Regex.Escape(funcion)}\s*\(",
                    RegexOptions.IgnoreCase))
                {
                    return Rechazar(
                        $"La función '{funcion}' no está permitida."
                    );
                }
            }

            // Bloqueo de palabras de escritura y administración.
            var palabrasEncontradas = Regex.Matches(
                consultaSinCadenas,
                @"\b[A-Za-z_][A-Za-z0-9_]*\b"
            );

            foreach (Match coincidencia in palabrasEncontradas)
            {
                if (PalabrasProhibidas.Contains(coincidencia.Value))
                {
                    return Rechazar(
                        $"La palabra '{coincidencia.Value}' no está permitida."
                    );
                }
            }

            // Se detectan las tablas utilizadas después de FROM y JOIN.
            // Esta versión exige nombres de tablas explícitos.
            var referenciasTablas = Regex.Matches(
                consultaSinCadenas,
                @"\b(?:FROM|JOIN)\s+((?:[A-Za-z_][A-Za-z0-9_]*\.)?[A-Za-z_][A-Za-z0-9_]*)",
                RegexOptions.IgnoreCase
            );

            if (referenciasTablas.Count == 0)
                return Rechazar("No se encontró una tabla válida en la consulta.");

            foreach (Match referencia in referenciasTablas)
            {
                string nombreTabla = referencia.Groups[1].Value;

                // No se permiten esquemas distintos de public.
                if (nombreTabla.Contains('.'))
                {
                    var partes = nombreTabla.Split('.');

                    if (partes.Length != 2 ||
                        !partes[0].Equals(
                            "public",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return Rechazar(
                            $"El esquema '{nombreTabla}' no está permitido."
                        );
                    }

                    nombreTabla = partes[1];
                }

                if (!TablasPermitidas.Contains(nombreTabla))
                {
                    return Rechazar(
                        $"La tabla '{nombreTabla}' no está autorizada."
                    );
                }
            }

            // Se rechazan referencias explícitas a esquemas internos.
            if (Regex.IsMatch(
                consultaSinCadenas,
                @"\b(information_schema|pg_catalog|pg_temp)\s*\.",
                RegexOptions.IgnoreCase))
            {
                return Rechazar("No se permite acceder a esquemas internos.");
            }

            return new ResultadoValidacionSql
            {
                EsValida = true,
                Mensaje = "Consulta aceptada."
            };
        }

        private static ResultadoValidacionSql Rechazar(string mensaje)
        {
            return new ResultadoValidacionSql
            {
                EsValida = false,
                Mensaje = mensaje
            };
        }
    }

    public class ResultadoValidacionSql
    {
        public bool EsValida { get; set; }

        public string Mensaje { get; set; } = string.Empty;
    }
}
