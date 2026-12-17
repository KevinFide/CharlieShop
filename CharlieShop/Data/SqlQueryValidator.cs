using System.Text.RegularExpressions;

namespace CharlieShop.Services
{
    public class SqlQueryValidator
    {
        private static readonly HashSet<string> TablasPermitidas = new(StringComparer.OrdinalIgnoreCase)
        {
            "producto", "inventario", "movimiento_inventario", "venta",
            "detalle_venta", "cliente", "cuenta_por_cobrar", "pago",
            "usuario", "rol", "notificacion", "respaldo"
        };

        // Funciones necesarias para agregaciones y análisis comerciales.
        // Cualquier otra llamada de función se rechaza por defecto.
        private static readonly HashSet<string> FuncionesPermitidas = new(StringComparer.OrdinalIgnoreCase)
        {
            "count", "sum", "avg", "min", "max", "round", "coalesce", "nullif",
            "lower", "upper", "trim", "btrim", "concat", "concat_ws", "date_trunc",
            "date_part", "extract", "greatest", "least", "abs", "to_char", "to_date",
            "string_agg", "array_agg"
        };

        private static readonly HashSet<string> PalabrasProhibidas = new(StringComparer.OrdinalIgnoreCase)
        {
            "INSERT", "UPDATE", "DELETE", "DROP", "ALTER", "TRUNCATE", "CREATE",
            "REPLACE", "GRANT", "REVOKE", "EXEC", "EXECUTE", "CALL", "COPY", "DO",
            "VACUUM", "ANALYZE", "REFRESH", "MERGE", "INTO", "LOCK", "SET", "RESET",
            "COMMIT", "ROLLBACK", "BEGIN", "SAVEPOINT", "RELEASE", "LISTEN", "NOTIFY",
            "UNLISTEN", "NEXTVAL", "SETVAL", "PG_NOTIFY", "PG_ADVISORY_LOCK",
            "PG_TRY_ADVISORY_LOCK", "PG_ADVISORY_XACT_LOCK", "PG_TERMINATE_BACKEND",
            "PG_CANCEL_BACKEND", "PG_RELOAD_CONF", "LO_IMPORT", "LO_EXPORT"
        };

        public ResultadoValidacionSql Validar(string? consulta)
        {
            if (string.IsNullOrWhiteSpace(consulta))
                return Rechazar("La consulta SQL está vacía.");

            consulta = consulta.Trim();
            if (consulta.Length > 10000)
                return Rechazar("La consulta supera el tamaño permitido.");

            // Rechazo temprano de comentarios, bloques anónimos y quoting alternativo.
            if (consulta.Contains("--", StringComparison.Ordinal) ||
                consulta.Contains("/*", StringComparison.Ordinal) ||
                consulta.Contains("*/", StringComparison.Ordinal) ||
                consulta.Contains("$$", StringComparison.Ordinal) ||
                Regex.IsMatch(consulta, @"\$[A-Za-z_][A-Za-z0-9_]*\$"))
                return Rechazar("No se permiten comentarios ni bloques SQL alternativos.");

            string sql = consulta.TrimEnd();
            if (sql.EndsWith(';')) sql = sql[..^1].TrimEnd();
            if (sql.Contains(';'))
                return Rechazar("No se permiten múltiples instrucciones SQL.");

            if (!Regex.IsMatch(sql, @"^SELECT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return Rechazar("Solo se permiten consultas SELECT.");

            // Evitamos estructuras difíciles de verificar con un validador léxico.
            string[] noPermitidas =
            {
                "WITH", "UNION", "INTERSECT", "EXCEPT", "INTO", "FOR UPDATE",
                "FOR SHARE", "FOR NO KEY UPDATE", "FOR KEY SHARE", "TABLESAMPLE",
                "LATERAL", "XMLTABLE", "JSON_TABLE"
            };
            foreach (string palabra in noPermitidas)
            {
                if (Regex.IsMatch(sql, $@"\b{Regex.Escape(palabra)}\b", RegexOptions.IgnoreCase))
                    return Rechazar($"La construcción SQL '{palabra}' no está permitida.");
            }

            // Retirar literales SQL antes de analizar identificadores y palabras clave.
            // E'...' se rechaza para evitar escapes que compliquen el análisis léxico.
            if (Regex.IsMatch(sql, @"\bE\s*'", RegexOptions.IgnoreCase))
                return Rechazar("No se permiten literales SQL con escapes especiales.");

            string sinCadenas = Regex.Replace(sql, @"'(?:''|[^'])*'", "''");
            if (sinCadenas.Contains('\0'))
                return Rechazar("La consulta contiene caracteres no permitidos.");

            // No se permiten comodines: SELECT * podría devolver columnas sensibles
            // aunque sus nombres no aparezcan explícitamente en el SQL.
            if (Regex.IsMatch(
                sinCadenas,
                @"\bSELECT\s+(?:[A-Za-z_][A-Za-z0-9_]*\s*\.\s*)?\*",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return Rechazar(
                    "No se permiten consultas con SELECT *; especifica únicamente las columnas necesarias.");
            }

            // Bloqueo explícito de columnas/identificadores de autenticación.
            // La lista de tablas permitidas no implica permiso para leer todas sus columnas.
            if (Regex.IsMatch(
                sinCadenas,
                @"\b[A-Za-z_][A-Za-z0-9_]*(?:contrasena|password|passwd|pwd|credential|credencial|token|secret|secreto|salt|_hash|hash_|api[_]?key|private[_]?key|access[_]?key|refresh[_]?token|security[_]?answer)[A-Za-z0-9_]*\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return Rechazar(
                    "La consulta intenta acceder a un identificador sensible de autenticación o credenciales.");
            }

            // No se permiten accesos a catálogos, esquemas internos ni nombres entrecomillados.
            if (Regex.IsMatch(sinCadenas, @"\b(information_schema|pg_catalog|pg_temp|pg_toast)\s*\.", RegexOptions.IgnoreCase))
                return Rechazar("No se permite acceder a esquemas internos.");
            if (Regex.IsMatch(sinCadenas, "\"[^\"]+\""))
                return Rechazar("Utiliza nombres de tablas y columnas sin comillas.");

            var tokens = Regex.Matches(sinCadenas, @"\b[A-Za-z_][A-Za-z0-9_]*\b");
            foreach (Match token in tokens)
            {
                if (PalabrasProhibidas.Contains(token.Value))
                    return Rechazar($"La palabra o función '{token.Value}' no está permitida.");
            }

            // Rechazar subconsultas: las consultas analíticas se construyen con JOIN y agregaciones.
            if (Regex.IsMatch(sinCadenas, @"\(\s*SELECT\b", RegexOptions.IgnoreCase))
                return Rechazar("No se permiten subconsultas anidadas en SQL dinámico.");

            // Rechazar joins implícitos por coma, que dificultan verificar cada origen.
            if (Regex.IsMatch(sinCadenas,
                @"\bFROM\s+(?:public\.)?[A-Za-z_][A-Za-z0-9_]*(?:\s+(?:AS\s+)?[A-Za-z_][A-Za-z0-9_]*)?\s*,",
                RegexOptions.IgnoreCase))
                return Rechazar("Utiliza JOIN explícitos en lugar de tablas separadas por comas.");

            // Todas las tablas deben ser explícitas y pertenecer a public.
            var referencias = Regex.Matches(
                sinCadenas,
                @"\b(?:FROM|JOIN)\s+(?:ONLY\s+)?((?:[A-Za-z_][A-Za-z0-9_]*\.)?[A-Za-z_][A-Za-z0-9_]*)",
                RegexOptions.IgnoreCase);

            if (referencias.Count == 0)
                return Rechazar("No se encontró una tabla autorizada en la consulta.");

            foreach (Match referencia in referencias)
            {
                string nombre = referencia.Groups[1].Value;
                if (nombre.Contains('.'))
                {
                    string[] partes = nombre.Split('.');
                    if (partes.Length != 2 || !partes[0].Equals("public", StringComparison.OrdinalIgnoreCase))
                        return Rechazar($"El esquema '{nombre}' no está permitido.");
                    nombre = partes[1];
                }
                if (!TablasPermitidas.Contains(nombre))
                    return Rechazar($"La tabla '{nombre}' no está autorizada.");
            }

            // No se permiten funciones arbitrarias. Solo funciones analíticas expresamente aprobadas.
            foreach (Match llamada in Regex.Matches(sinCadenas, @"\b([A-Za-z_][A-Za-z0-9_]*)\s*\(", RegexOptions.IgnoreCase))
            {
                string funcion = llamada.Groups[1].Value;
                if (new[] { "IN", "EXISTS", "FILTER", "OVER", "PARTITION", "ORDER", "CAST", "AS" }
                    .Contains(funcion, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (!FuncionesPermitidas.Contains(funcion))
                    return Rechazar($"La función '{funcion}' no está autorizada para consultas dinámicas.");
            }

            return new ResultadoValidacionSql { EsValida = true, Mensaje = "Consulta aceptada." };
        }

        private static ResultadoValidacionSql Rechazar(string mensaje) =>
            new() { EsValida = false, Mensaje = mensaje };
    }

    public class ResultadoValidacionSql
    {
        public bool EsValida { get; set; }
        public string Mensaje { get; set; } = string.Empty;
    }
}
