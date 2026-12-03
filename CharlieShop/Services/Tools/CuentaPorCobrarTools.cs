
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class CuentaPorCobrarTools
    {
        private readonly DbConnection _dbConnection;

        public CuentaPorCobrarTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<IEnumerable<object>> ConsultarCuentasAsync(
            string? busqueda = null,
            string? estado = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    cx.id_cxc AS IdCuenta,
                    cx.cliente_id AS IdCliente,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS Cliente,
                    cx.venta_id AS IdVenta,
                    cx.fecha AS Fecha,
                    cx.fecha_vencimiento AS FechaVencimiento,
                    cx.total AS Total,
                    cx.saldo_pendiente AS SaldoPendiente,
                    CASE
                        WHEN cx.saldo_pendiente <= 0 THEN 'PAGADA'
                        WHEN cx.fecha_vencimiento < CURRENT_DATE
                            THEN 'VENCIDA'
                        ELSE cx.estado
                    END AS Estado
                FROM cuenta_por_cobrar cx
                INNER JOIN cliente c
                    ON c.id_cliente = cx.cliente_id
                WHERE
                    (
                        @Busqueda IS NULL
                        OR CAST(cx.id_cxc AS TEXT) = @Busqueda
                        OR CAST(cx.venta_id AS TEXT) = @Busqueda
                        OR c.nombre ILIKE '%' || @Busqueda || '%'
                        OR c.apellido ILIKE '%' || @Busqueda || '%'
                        OR CONCAT_WS(' ', c.nombre, c.apellido)
                            ILIKE '%' || @Busqueda || '%'
                        OR c.identificacion ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @Estado IS NULL
                        OR (
                            CASE
                                WHEN cx.saldo_pendiente <= 0 THEN 'PAGADA'
                                WHEN cx.fecha_vencimiento < CURRENT_DATE
                                    THEN 'VENCIDA'
                                ELSE cx.estado
                            END
                        ) = @Estado
                    )
                ORDER BY cx.fecha_vencimiento ASC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),

                Estado = string.IsNullOrWhiteSpace(estado)
                    ? null
                    : estado.Trim().ToUpperInvariant()
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ObtenerCuentaPorIdAsync(int idCuenta)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    cx.id_cxc AS IdCuenta,
                    cx.cliente_id AS IdCliente,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS Cliente,
                    c.identificacion AS Identificacion,
                    c.telefono AS Telefono,
                    c.email AS Email,
                    cx.venta_id AS IdVenta,
                    cx.fecha AS Fecha,
                    cx.fecha_vencimiento AS FechaVencimiento,
                    cx.total AS Total,
                    cx.saldo_pendiente AS SaldoPendiente,
                    CASE
                        WHEN cx.saldo_pendiente <= 0 THEN 'PAGADA'
                        WHEN cx.fecha_vencimiento < CURRENT_DATE
                            THEN 'VENCIDA'
                        ELSE cx.estado
                    END AS Estado
                FROM cuenta_por_cobrar cx
                INNER JOIN cliente c
                    ON c.id_cliente = cx.cliente_id
                WHERE cx.id_cxc = @IdCuenta;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdCuenta = idCuenta }
            );
        }

        public async Task<IEnumerable<object>> ConsultarCuentasVencidasAsync(
            string? busqueda = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    cx.id_cxc AS IdCuenta,
                    cx.venta_id AS IdVenta,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS Cliente,
                    c.identificacion AS Identificacion,
                    c.telefono AS Telefono,
                    c.email AS Email,
                    cx.fecha AS Fecha,
                    cx.fecha_vencimiento AS FechaVencimiento,
                    cx.total AS Total,
                    cx.saldo_pendiente AS SaldoPendiente,
                    CURRENT_DATE - cx.fecha_vencimiento AS DiasVencida,
                    'VENCIDA' AS Estado
                FROM cuenta_por_cobrar cx
                INNER JOIN cliente c
                    ON c.id_cliente = cx.cliente_id
                WHERE cx.saldo_pendiente > 0
                  AND cx.fecha_vencimiento < CURRENT_DATE
                  AND (
                      @Busqueda IS NULL
                      OR c.nombre ILIKE '%' || @Busqueda || '%'
                      OR c.apellido ILIKE '%' || @Busqueda || '%'
                      OR CONCAT_WS(' ', c.nombre, c.apellido)
                          ILIKE '%' || @Busqueda || '%'
                      OR c.identificacion ILIKE '%' || @Busqueda || '%'
                  )
                ORDER BY cx.fecha_vencimiento ASC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim()
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object> ConsultarResumenCuentasAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) FILTER (
                        WHERE saldo_pendiente > 0
                    ) AS CuentasPendientes,

                    COUNT(*) FILTER (
                        WHERE saldo_pendiente > 0
                          AND fecha_vencimiento < CURRENT_DATE
                    ) AS CuentasVencidas,

                    COUNT(*) FILTER (
                        WHERE saldo_pendiente <= 0
                    ) AS CuentasPagadas,

                    COALESCE(
                        SUM(saldo_pendiente) FILTER (
                            WHERE saldo_pendiente > 0
                        ),
                        0
                    ) AS SaldoTotalPendiente,

                    COALESCE(
                        SUM(saldo_pendiente) FILTER (
                            WHERE saldo_pendiente > 0
                              AND fecha_vencimiento < CURRENT_DATE
                        ),
                        0
                    ) AS SaldoTotalVencido

                FROM cuenta_por_cobrar;
                """;

            return await connection.QueryFirstAsync(sql);
        }
    }
}
