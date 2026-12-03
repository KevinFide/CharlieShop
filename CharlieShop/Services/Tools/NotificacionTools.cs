
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class NotificacionTools
    {
        private readonly DbConnection _dbConnection;

        public NotificacionTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<IEnumerable<object>> ConsultarNotificacionesAsync(
            string? busqueda = null,
            string? tipo = null,
            bool? leida = null,
            bool? activa = true)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    n.id_notificacion AS IdNotificacion,
                    n.tipo AS Tipo,
                    n.titulo AS Titulo,
                    n.mensaje AS Mensaje,
                    n.id_producto AS IdProducto,
                    p.codigo AS CodigoProducto,
                    p.nombre AS Producto,
                    n.fecha_creacion AS FechaCreacion,
                    n.leida AS Leida,
                    n.activa AS Activa
                FROM notificacion n
                LEFT JOIN producto p
                    ON p.id_producto = n.id_producto
                WHERE
                    (
                        @Busqueda IS NULL
                        OR CAST(n.id_notificacion AS TEXT) = @Busqueda
                        OR n.titulo ILIKE '%' || @Busqueda || '%'
                        OR n.mensaje ILIKE '%' || @Busqueda || '%'
                        OR n.tipo ILIKE '%' || @Busqueda || '%'
                        OR p.nombre ILIKE '%' || @Busqueda || '%'
                        OR p.codigo ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @Tipo IS NULL
                        OR n.tipo = @Tipo
                    )
                    AND (
                        @Leida IS NULL
                        OR n.leida = @Leida
                    )
                    AND (
                        @Activa IS NULL
                        OR n.activa = @Activa
                    )
                ORDER BY n.fecha_creacion DESC, n.id_notificacion DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),

                Tipo = string.IsNullOrWhiteSpace(tipo)
                    ? null
                    : tipo.Trim().ToUpperInvariant(),

                Leida = leida,
                Activa = activa
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ObtenerNotificacionPorIdAsync(
            int idNotificacion)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    n.id_notificacion AS IdNotificacion,
                    n.tipo AS Tipo,
                    n.titulo AS Titulo,
                    n.mensaje AS Mensaje,
                    n.id_producto AS IdProducto,
                    p.codigo AS CodigoProducto,
                    p.nombre AS Producto,
                    p.categoria AS Categoria,
                    n.fecha_creacion AS FechaCreacion,
                    n.leida AS Leida,
                    n.activa AS Activa
                FROM notificacion n
                LEFT JOIN producto p
                    ON p.id_producto = n.id_producto
                WHERE n.id_notificacion = @IdNotificacion;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdNotificacion = idNotificacion }
            );
        }

        public async Task<IEnumerable<object>> ConsultarNotificacionesNoLeidasAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    n.id_notificacion AS IdNotificacion,
                    n.tipo AS Tipo,
                    n.titulo AS Titulo,
                    n.mensaje AS Mensaje,
                    n.id_producto AS IdProducto,
                    p.nombre AS Producto,
                    n.fecha_creacion AS FechaCreacion
                FROM notificacion n
                LEFT JOIN producto p
                    ON p.id_producto = n.id_producto
                WHERE n.activa = TRUE
                  AND n.leida = FALSE
                ORDER BY n.fecha_creacion DESC;
                """;

            var resultado = await connection.QueryAsync(sql);

            return resultado.Select(x => (object)x);
        }

        public async Task<IEnumerable<object>> ConsultarNotificacionesPorProductoAsync(
            int idProducto)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    n.id_notificacion AS IdNotificacion,
                    n.tipo AS Tipo,
                    n.titulo AS Titulo,
                    n.mensaje AS Mensaje,
                    n.fecha_creacion AS FechaCreacion,
                    n.leida AS Leida,
                    n.activa AS Activa
                FROM notificacion n
                WHERE n.id_producto = @IdProducto
                ORDER BY n.fecha_creacion DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdProducto = idProducto
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object> ConsultarResumenNotificacionesAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) FILTER (
                        WHERE activa = TRUE
                    ) AS TotalActivas,

                    COUNT(*) FILTER (
                        WHERE activa = TRUE AND leida = FALSE
                    ) AS TotalNoLeidas,

                    COUNT(*) FILTER (
                        WHERE activa = TRUE AND leida = TRUE
                    ) AS TotalLeidas,

                    COUNT(*) FILTER (
                        WHERE activa = TRUE
                          AND tipo = 'STOCK_BAJO'
                    ) AS TotalStockBajo,

                    COUNT(*) FILTER (
                        WHERE activa = FALSE
                    ) AS TotalInactivas

                FROM notificacion;
                """;

            return await connection.QueryFirstAsync(sql);
        }
    }
}
