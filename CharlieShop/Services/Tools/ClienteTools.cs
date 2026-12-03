using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class ClienteTools
    {
        private readonly DbConnection _dbConnection;

        public ClienteTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<IEnumerable<object>> ConsultarClientesAsync(
            string? busqueda = null,
            bool? estado = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    c.id_cliente AS IdCliente,
                    c.nombre AS Nombre,
                    c.apellido AS Apellido,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS NombreCompleto,
                    c.identificacion AS Identificacion,
                    c.telefono AS Telefono,
                    c.email AS Email,
                    c.direccion AS Direccion,
                    c.fecha_registro AS FechaRegistro,
                    c.estado AS Estado
                FROM cliente c
                WHERE
                    (
                        @Busqueda IS NULL
                        OR c.nombre ILIKE '%' || @Busqueda || '%'
                        OR c.apellido ILIKE '%' || @Busqueda || '%'
                        OR CONCAT_WS(' ', c.nombre, c.apellido)
                            ILIKE '%' || @Busqueda || '%'
                        OR c.identificacion ILIKE '%' || @Busqueda || '%'
                        OR c.telefono ILIKE '%' || @Busqueda || '%'
                        OR c.email ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @Estado IS NULL
                        OR c.estado = @Estado
                    )
                ORDER BY c.id_cliente DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),

                Estado = estado
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ObtenerClientePorIdAsync(
            int idCliente)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    c.id_cliente AS IdCliente,
                    c.nombre AS Nombre,
                    c.apellido AS Apellido,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS NombreCompleto,
                    c.identificacion AS Identificacion,
                    c.telefono AS Telefono,
                    c.email AS Email,
                    c.direccion AS Direccion,
                    c.fecha_registro AS FechaRegistro,
                    c.estado AS Estado
                FROM cliente c
                WHERE c.id_cliente = @IdCliente;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdCliente = idCliente }
            );
        }

        public async Task<IEnumerable<object>>
            ConsultarComprasClienteAsync(int idCliente)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    v.id_venta AS IdVenta,
                    v.fecha AS Fecha,
                    v.total AS Total,
                    v.descuento AS Descuento,
                    v.impuesto AS Impuesto,
                    v.total_neto AS TotalNeto,
                    v.forma_pago AS FormaPago,
                    v.estado AS Estado
                FROM venta v
                INNER JOIN cliente c
                    ON c.id_cliente = v.cliente_id
                WHERE c.id_cliente = @IdCliente
                ORDER BY v.fecha DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdCliente = idCliente
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ConsultarResumenClienteAsync(
            int idCliente)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    c.id_cliente AS IdCliente,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS NombreCompleto,
                    COUNT(DISTINCT v.id_venta) FILTER (
                        WHERE v.estado <> 'CANCELADA'
                    ) AS CantidadCompras,
                    COALESCE(
                        SUM(v.total_neto) FILTER (
                            WHERE v.estado <> 'CANCELADA'
                        ),
                        0
                    ) AS TotalCompras,
                    COALESCE((
                        SELECT SUM(cx.saldo_pendiente)
                        FROM cuenta_por_cobrar cx
                        WHERE cx.cliente_id = c.id_cliente
                          AND cx.saldo_pendiente > 0
                    ), 0) AS SaldoPendiente
                FROM cliente c
                LEFT JOIN venta v
                    ON v.cliente_id = c.id_cliente
                WHERE c.id_cliente = @IdCliente
                GROUP BY
                    c.id_cliente,
                    c.nombre,
                    c.apellido;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdCliente = idCliente }
            );
        }
        public async Task<int> ContarClientesAsync(bool? estado = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT COUNT(*)
                FROM cliente
                WHERE (@Estado IS NULL OR estado = @Estado);
                """;

            return await connection.ExecuteScalarAsync<int>(
                sql,
                new { Estado = estado }
            );
        }

        public async Task<object> ConsultarResumenClientesAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) AS TotalClientes,
                    COUNT(*) FILTER (WHERE estado = TRUE) AS ClientesActivos,
                    COUNT(*) FILTER (WHERE estado = FALSE) AS ClientesInactivos
                FROM cliente;
                """;

            return await connection.QueryFirstAsync(sql);
        }

    }
}
