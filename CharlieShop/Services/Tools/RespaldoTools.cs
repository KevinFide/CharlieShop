
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class RespaldoTools
    {
        private readonly DbConnection _dbConnection;

        public RespaldoTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<IEnumerable<object>> ConsultarRespaldosAsync(
            string? busqueda = null,
            string? tipo = null,
            string? estado = null,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    r.id_respaldo AS IdRespaldo,
                    r.fecha_hora AS FechaHora,
                    r.tipo AS Tipo,
                    r.ruta_archivo AS RutaArchivo,
                    r.estado AS Estado,
                    r.observaciones AS Observaciones,
                    r.usuario_id AS IdUsuario,
                    u.nombre AS Usuario
                FROM respaldo r
                LEFT JOIN usuario u
                    ON u.id_usuario = r.usuario_id
                WHERE
                    (
                        @Busqueda IS NULL
                        OR CAST(r.id_respaldo AS TEXT) = @Busqueda
                        OR r.ruta_archivo ILIKE '%' || @Busqueda || '%'
                        OR r.observaciones ILIKE '%' || @Busqueda || '%'
                        OR u.nombre ILIKE '%' || @Busqueda || '%'
                        OR u.usuario ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @Tipo IS NULL
                        OR r.tipo = @Tipo
                    )
                    AND (
                        @Estado IS NULL
                        OR r.estado = @Estado
                    )
                    AND (
                        @FechaInicio IS NULL
                        OR r.fecha_hora >= @FechaInicio
                    )
                    AND (
                        @FechaFin IS NULL
                        OR r.fecha_hora < @FechaFin
                    )
                ORDER BY r.fecha_hora DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),

                Tipo = string.IsNullOrWhiteSpace(tipo)
                    ? null
                    : tipo.Trim().ToUpperInvariant(),

                Estado = string.IsNullOrWhiteSpace(estado)
                    ? null
                    : estado.Trim().ToUpperInvariant(),

                FechaInicio = fechaInicio?.Date,
                FechaFin = fechaFin?.Date.AddDays(1)
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ObtenerRespaldoPorIdAsync(int idRespaldo)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    r.id_respaldo AS IdRespaldo,
                    r.fecha_hora AS FechaHora,
                    r.tipo AS Tipo,
                    r.ruta_archivo AS RutaArchivo,
                    r.estado AS Estado,
                    r.observaciones AS Observaciones,
                    r.usuario_id AS IdUsuario,
                    u.nombre AS Usuario,
                    u.usuario AS NombreUsuario
                FROM respaldo r
                LEFT JOIN usuario u
                    ON u.id_usuario = r.usuario_id
                WHERE r.id_respaldo = @IdRespaldo;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdRespaldo = idRespaldo }
            );
        }

        public async Task<IEnumerable<object>> ConsultarUltimosRespaldosAsync(
            int cantidad = 10)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    r.id_respaldo AS IdRespaldo,
                    r.fecha_hora AS FechaHora,
                    r.tipo AS Tipo,
                    r.estado AS Estado,
                    r.observaciones AS Observaciones,
                    u.nombre AS Usuario
                FROM respaldo r
                LEFT JOIN usuario u
                    ON u.id_usuario = r.usuario_id
                ORDER BY r.fecha_hora DESC
                LIMIT @Cantidad;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Cantidad = Math.Clamp(cantidad, 1, 100)
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object> ConsultarResumenRespaldosAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) AS TotalRespaldos,

                    COUNT(*) FILTER (
                        WHERE estado = 'VALIDO'
                    ) AS RespaldosValidos,

                    COUNT(*) FILTER (
                        WHERE estado = 'FALLIDO'
                    ) AS RespaldosFallidos,

                    COUNT(*) FILTER (
                        WHERE estado = 'INVALIDO'
                    ) AS RespaldosInvalidos,

                    COUNT(*) FILTER (
                        WHERE tipo = 'MANUAL'
                    ) AS RespaldosManuales,

                    COUNT(*) FILTER (
                        WHERE tipo = 'PROGRAMADO'
                    ) AS RespaldosProgramados,

                    MAX(fecha_hora) AS FechaUltimoRespaldo

                FROM respaldo;
                """;

            return await connection.QueryFirstAsync(sql);
        }
    }
}
