using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class MovimientoInventarioTools
    {
        private readonly DbConnection _dbConnection;

        public MovimientoInventarioTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<IEnumerable<object>> ConsultarMovimientosAsync(
            string? busqueda = null,
            string? tipoMovimiento = null,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    m.id_movimiento AS IdMovimiento,
                    m.inventario_id AS IdInventario,
                    i.producto_id AS IdProducto,
                    p.codigo AS CodigoProducto,
                    p.nombre AS Producto,
                    m.tipo_movimiento AS TipoMovimiento,
                    m.cantidad AS Cantidad,
                    m.fecha AS Fecha,
                    m.referencia AS Referencia,
                    m.observaciones AS Observaciones,
                    m.usuario_id AS IdUsuario,
                    u.nombre AS NombreUsuario,
                    u.usuario AS Usuario
                FROM movimiento_inventario m
                INNER JOIN inventario i
                    ON i.id_inventario = m.inventario_id
                INNER JOIN producto p
                    ON p.id_producto = i.producto_id
                LEFT JOIN usuario u
                    ON u.id_usuario = m.usuario_id
                WHERE
                    (
                        @Busqueda IS NULL
                        OR p.nombre ILIKE '%' || @Busqueda || '%'
                        OR p.codigo ILIKE '%' || @Busqueda || '%'
                        OR m.referencia ILIKE '%' || @Busqueda || '%'
                        OR m.observaciones ILIKE '%' || @Busqueda || '%'
                        OR u.nombre ILIKE '%' || @Busqueda || '%'
                        OR u.usuario ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @TipoMovimiento IS NULL
                        OR m.tipo_movimiento ILIKE @TipoMovimiento
                    )
                    AND (
                        @FechaInicio IS NULL
                        OR m.fecha >= @FechaInicio
                    )
                    AND (
                        @FechaFin IS NULL
                        OR m.fecha < @FechaFin
                    )
                ORDER BY m.fecha DESC, m.id_movimiento DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),

                TipoMovimiento = string.IsNullOrWhiteSpace(tipoMovimiento)
                    ? null
                    : tipoMovimiento.Trim(),

                FechaInicio = fechaInicio?.Date,
                FechaFin = fechaFin?.Date.AddDays(1)
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ObtenerMovimientoPorIdAsync(
            int idMovimiento)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    m.id_movimiento AS IdMovimiento,
                    m.inventario_id AS IdInventario,
                    i.producto_id AS IdProducto,
                    p.codigo AS CodigoProducto,
                    p.nombre AS Producto,
                    m.tipo_movimiento AS TipoMovimiento,
                    m.cantidad AS Cantidad,
                    m.fecha AS Fecha,
                    m.referencia AS Referencia,
                    m.observaciones AS Observaciones,
                    m.usuario_id AS IdUsuario,
                    u.nombre AS NombreUsuario,
                    u.usuario AS Usuario
                FROM movimiento_inventario m
                INNER JOIN inventario i
                    ON i.id_inventario = m.inventario_id
                INNER JOIN producto p
                    ON p.id_producto = i.producto_id
                LEFT JOIN usuario u
                    ON u.id_usuario = m.usuario_id
                WHERE m.id_movimiento = @IdMovimiento;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdMovimiento = idMovimiento }
            );
        }

        public async Task<IEnumerable<object>> ConsultarMovimientosPorProductoAsync(
            int idProducto)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    m.id_movimiento AS IdMovimiento,
                    m.tipo_movimiento AS TipoMovimiento,
                    m.cantidad AS Cantidad,
                    m.fecha AS Fecha,
                    m.referencia AS Referencia,
                    m.observaciones AS Observaciones,
                    u.nombre AS NombreUsuario,
                    u.usuario AS Usuario
                FROM movimiento_inventario m
                INNER JOIN inventario i
                    ON i.id_inventario = m.inventario_id
                LEFT JOIN usuario u
                    ON u.id_usuario = m.usuario_id
                WHERE i.producto_id = @IdProducto
                ORDER BY m.fecha DESC, m.id_movimiento DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdProducto = idProducto
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<IEnumerable<object>> ConsultarMovimientosRecientesAsync(
            int cantidad = 10)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    m.id_movimiento AS IdMovimiento,
                    i.producto_id AS IdProducto,
                    p.codigo AS CodigoProducto,
                    p.nombre AS Producto,
                    m.tipo_movimiento AS TipoMovimiento,
                    m.cantidad AS Cantidad,
                    m.fecha AS Fecha,
                    m.referencia AS Referencia,
                    u.nombre AS NombreUsuario
                FROM movimiento_inventario m
                INNER JOIN inventario i
                    ON i.id_inventario = m.inventario_id
                INNER JOIN producto p
                    ON p.id_producto = i.producto_id
                LEFT JOIN usuario u
                    ON u.id_usuario = m.usuario_id
                ORDER BY m.fecha DESC, m.id_movimiento DESC
                LIMIT @Cantidad;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Cantidad = Math.Clamp(cantidad, 1, 100)
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ConsultarResumenMovimientosAsync(
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) AS TotalMovimientos,
                    COUNT(*) FILTER (
                        WHERE UPPER(tipo_movimiento) = 'ENTRADA'
                    ) AS TotalEntradas,
                    COUNT(*) FILTER (
                        WHERE UPPER(tipo_movimiento) = 'SALIDA'
                    ) AS TotalSalidas,
                    COALESCE(
                        SUM(cantidad) FILTER (
                            WHERE UPPER(tipo_movimiento) = 'ENTRADA'
                        ),
                        0
                    ) AS CantidadEntradas,
                    COALESCE(
                        SUM(cantidad) FILTER (
                            WHERE UPPER(tipo_movimiento) = 'SALIDA'
                        ),
                        0
                    ) AS CantidadSalidas
                FROM movimiento_inventario
                WHERE
                    (
                        @FechaInicio IS NULL
                        OR fecha >= @FechaInicio
                    )
                    AND (
                        @FechaFin IS NULL
                        OR fecha < @FechaFin
                    );
                """;

            return await connection.QueryFirstOrDefaultAsync(sql, new
            {
                FechaInicio = fechaInicio?.Date,
                FechaFin = fechaFin?.Date.AddDays(1)
            });
        }
    }
}