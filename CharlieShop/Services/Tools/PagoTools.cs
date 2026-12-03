using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class PagoTools
    {
        private readonly DbConnection _dbConnection;

        public PagoTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<IEnumerable<object>> ConsultarPagosAsync(
            string? busqueda = null,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_pago AS IdPago,
                    p.cxc_id AS IdCuenta,
                    cx.venta_id AS IdVenta,
                    cx.cliente_id AS IdCliente,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS Cliente,
                    p.fecha_pago AS FechaPago,
                    p.monto AS Monto,
                    p.metodo_pago AS MetodoPago,
                    p.referencia AS Referencia,
                    p.observaciones AS Observaciones,
                    p.usuario_id AS IdUsuario,
                    u.nombre AS Colaborador,
                    u.usuario AS Usuario
                FROM pago p
                INNER JOIN cuenta_por_cobrar cx
                    ON cx.id_cxc = p.cxc_id
                INNER JOIN cliente c
                    ON c.id_cliente = cx.cliente_id
                INNER JOIN usuario u
                    ON u.id_usuario = p.usuario_id
                WHERE
                    (
                        @Busqueda IS NULL
                        OR CAST(p.id_pago AS TEXT) = @Busqueda
                        OR CAST(p.cxc_id AS TEXT) = @Busqueda
                        OR CAST(cx.venta_id AS TEXT) = @Busqueda
                        OR c.nombre ILIKE '%' || @Busqueda || '%'
                        OR c.apellido ILIKE '%' || @Busqueda || '%'
                        OR CONCAT_WS(' ', c.nombre, c.apellido)
                            ILIKE '%' || @Busqueda || '%'
                        OR p.referencia ILIKE '%' || @Busqueda || '%'
                        OR p.metodo_pago ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @FechaInicio IS NULL
                        OR p.fecha_pago >= @FechaInicio
                    )
                    AND (
                        @FechaFin IS NULL
                        OR p.fecha_pago < @FechaFin + INTERVAL '1 day'
                    )
                ORDER BY p.fecha_pago DESC, p.id_pago DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),
                FechaInicio = fechaInicio?.Date,
                FechaFinExclusiva = fechaFin?.Date.AddDays(1)
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object?> ObtenerPagoPorIdAsync(int idPago)
        {
            if (idPago <= 0)
            {
                return null;
            }

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_pago AS IdPago,
                    p.cxc_id AS IdCuenta,
                    cx.venta_id AS IdVenta,
                    cx.cliente_id AS IdCliente,
                    BTRIM(CONCAT_WS(' ', c.nombre, c.apellido))
                        AS Cliente,
                    c.identificacion AS Identificacion,
                    p.fecha_pago AS FechaPago,
                    p.monto AS Monto,
                    p.metodo_pago AS MetodoPago,
                    p.referencia AS Referencia,
                    p.observaciones AS Observaciones,
                    p.usuario_id AS IdUsuario,
                    u.nombre AS Colaborador,
                    u.usuario AS Usuario
                FROM pago p
                INNER JOIN cuenta_por_cobrar cx
                    ON cx.id_cxc = p.cxc_id
                INNER JOIN cliente c
                    ON c.id_cliente = cx.cliente_id
                INNER JOIN usuario u
                    ON u.id_usuario = p.usuario_id
                WHERE p.id_pago = @IdPago;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdPago = idPago }
            );
        }

        public async Task<IEnumerable<object>> ConsultarPagosPorCuentaAsync(
            int idCuenta)
        {
            if (idCuenta <= 0)
            {
                return Enumerable.Empty<object>();
            }

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_pago AS IdPago,
                    p.cxc_id AS IdCuenta,
                    p.fecha_pago AS FechaPago,
                    p.monto AS Monto,
                    p.metodo_pago AS MetodoPago,
                    p.referencia AS Referencia,
                    p.observaciones AS Observaciones,
                    p.usuario_id AS IdUsuario,
                    u.nombre AS Colaborador,
                    u.usuario AS Usuario
                FROM pago p
                INNER JOIN usuario u
                    ON u.id_usuario = p.usuario_id
                WHERE p.cxc_id = @IdCuenta
                ORDER BY p.fecha_pago DESC, p.id_pago DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdCuenta = idCuenta
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<IEnumerable<object>> ConsultarPagosPorClienteAsync(
            int idCliente)
        {
            if (idCliente <= 0)
            {
                return Enumerable.Empty<object>();
            }

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_pago AS IdPago,
                    p.cxc_id AS IdCuenta,
                    cx.venta_id AS IdVenta,
                    p.fecha_pago AS FechaPago,
                    p.monto AS Monto,
                    p.metodo_pago AS MetodoPago,
                    p.referencia AS Referencia,
                    p.observaciones AS Observaciones,
                    u.nombre AS Colaborador,
                    u.usuario AS Usuario
                FROM pago p
                INNER JOIN cuenta_por_cobrar cx
                    ON cx.id_cxc = p.cxc_id
                INNER JOIN usuario u
                    ON u.id_usuario = p.usuario_id
                WHERE cx.cliente_id = @IdCliente
                ORDER BY p.fecha_pago DESC, p.id_pago DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdCliente = idCliente
            });

            return resultado.Select(x => (object)x);
        }

        public async Task<object> ConsultarResumenPagosAsync(
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) AS CantidadPagos,
                    COALESCE(SUM(monto), 0) AS TotalRecaudado,
                    COALESCE(AVG(monto), 0) AS PromedioPago,
                    MIN(fecha_pago) AS PrimerPago,
                    MAX(fecha_pago) AS UltimoPago
                FROM pago
                WHERE
                    (
                        @FechaInicio IS NULL
                        OR fecha_pago >= @FechaInicio
                    )
                    AND (
                        @FechaFin IS NULL
                        OR fecha_pago < @FechaFinExclusiva
                    );
                """;

            return await connection.QueryFirstAsync(sql, new
            {
                FechaInicio = fechaInicio?.Date,
                FechaFinExclusiva = fechaFin?.Date.AddDays(1)
            });
        }
    }
}
