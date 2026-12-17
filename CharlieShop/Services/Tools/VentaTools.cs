
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class VentaTools
    {
        private readonly DbConnection _dbConnection;

        public VentaTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        // Consultar ventas con filtros opcionales.
        public async Task<IEnumerable<object>> ConsultarVentasAsync(
            string? busqueda = null,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null,
            string? estado = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    v.id_venta AS IdVenta,
                    v.codigo_venta AS CodigoVenta,
                    v.fecha AS Fecha,
                    v.total AS Total,
                    v.descuento AS Descuento,
                    v.impuesto AS Impuesto,
                    v.total_neto AS TotalNeto,
                    v.forma_pago AS FormaPago,
                    v.estado AS Estado,
                    v.cliente_id AS IdCliente,
                    COALESCE(
                        NULLIF(
                            BTRIM(CONCAT_WS(' ', c.nombre, c.apellido)),
                            ''
                        ),
                        'Cliente general'
                    ) AS Cliente
                FROM venta v
                LEFT JOIN cliente c
                    ON c.id_cliente = v.cliente_id
                WHERE
                    (
                        @Busqueda IS NULL
                        OR CAST(v.id_venta AS TEXT) = @Busqueda
                        OR c.nombre ILIKE '%' || @Busqueda || '%'
                        OR c.apellido ILIKE '%' || @Busqueda || '%'
                        OR CONCAT_WS(' ', c.nombre, c.apellido)
                            ILIKE '%' || @Busqueda || '%'
                    )
                    AND v.fecha >= COALESCE(
                        CAST(@FechaInicio AS timestamp),
                        '-infinity'::timestamp
                    )
                    AND v.fecha < COALESCE(
                        CAST(@FechaFinExclusiva AS timestamp),
                        'infinity'::timestamp
                    )
                    AND (
                        (@Estado IS NULL AND UPPER(v.estado) <> 'CANCELADA')
                        OR (@Estado IS NOT NULL AND UPPER(v.estado) = @Estado)
                    )
                ORDER BY v.fecha DESC;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim(),

                FechaInicio = fechaInicio?.Date,
                FechaFinExclusiva = fechaFin?.Date.AddDays(1),

                Estado = NormalizarEstadoVenta(estado)
            });

            return resultado.Select(x => (object)x);
        }

        // Convierte las expresiones habituales a los valores reales almacenados.
        private static string? NormalizarEstadoVenta(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return null;

            string normalizado = estado.Trim()
                .Replace(' ', '_')
                .Replace('-', '_')
                .ToUpperInvariant();

            return normalizado switch
            {
                "EN_PROCESO" or "ENPROCESO" => "EN_PROCESO",
                "FINALIZADA" or "FINALIZADO" => "FINALIZADA",
                "CANCELADA" or "CANCELADO" => "CANCELADA",
                _ => normalizado
            };
        }

        // Cuenta ventas por estado sin traer todos los registros.
        public async Task<int> ContarVentasPorEstadoAsync(
            string estado,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            if (string.IsNullOrWhiteSpace(estado))
                throw new ArgumentException("Debe indicar un estado de venta.", nameof(estado));

            if (fechaInicio.HasValue && fechaFin.HasValue &&
                fechaInicio.Value.Date > fechaFin.Value.Date)
            {
                throw new ArgumentException(
                    "La fecha inicial no puede ser posterior a la fecha final.");
            }

            string estadoNormalizado = NormalizarEstadoVenta(estado)
                ?? throw new ArgumentException("El estado de venta no es válido.", nameof(estado));

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT COUNT(*)::int
                FROM venta
                WHERE UPPER(COALESCE(estado, '')) = @Estado
                  AND fecha >= COALESCE(
                      CAST(@FechaInicio AS timestamp),
                      '-infinity'::timestamp
                  )
                  AND fecha < COALESCE(
                      CAST(@FechaFinExclusiva AS timestamp),
                      'infinity'::timestamp
                  );
                """;

            return await connection.QuerySingleAsync<int>(sql, new
            {
                Estado = estadoNormalizado,
                FechaInicio = fechaInicio?.Date,
                FechaFinExclusiva = fechaFin?.Date.AddDays(1)
            });
        }

        // Consultar una venta específica por su ID.
        public async Task<object?> ObtenerVentaPorIdAsync(int idVenta)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    v.id_venta AS IdVenta,
                    v.codigo_venta AS CodigoVenta,
                    v.fecha AS Fecha,
                    v.total AS Total,
                    v.descuento AS Descuento,
                    v.impuesto AS Impuesto,
                    v.total_neto AS TotalNeto,
                    v.forma_pago AS FormaPago,
                    v.estado AS Estado,
                    v.cliente_id AS IdCliente,
                    COALESCE(
                        NULLIF(
                            BTRIM(CONCAT_WS(' ', c.nombre, c.apellido)),
                            ''
                        ),
                        'Cliente general'
                    ) AS Cliente
                FROM venta v
                LEFT JOIN cliente c
                    ON c.id_cliente = v.cliente_id
                WHERE v.id_venta = @IdVenta;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdVenta = idVenta }
            );
        }

        // Consultar los productos incluidos en una venta.
        public async Task<IEnumerable<object>> ConsultarDetalleVentaAsync(
            int idVenta)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    dv.id_detalle_venta AS IdDetalleVenta,
                    dv.venta_id AS IdVenta,
                    dv.producto_id AS IdProducto,
                    p.codigo AS CodigoProducto,
                    p.nombre AS Producto,
                    dv.cantidad AS Cantidad,
                    dv.precio_unitario AS PrecioUnitario,
                    dv.descuento AS Descuento,
                    dv.impuesto AS Impuesto,
                    dv.subtotal AS Subtotal
                FROM detalle_venta dv
                INNER JOIN producto p
                    ON p.id_producto = dv.producto_id
                WHERE dv.venta_id = @IdVenta
                ORDER BY dv.id_detalle_venta;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdVenta = idVenta
            });

            return resultado.Select(x => (object)x);
        }

        // Consultar las ventas más recientes.
        public async Task<IEnumerable<object>> ConsultarVentasRecientesAsync(
            int cantidad = 10)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    v.id_venta AS IdVenta,
                    v.codigo_venta AS CodigoVenta,
                    v.fecha AS Fecha,
                    COALESCE(
                        NULLIF(
                            BTRIM(CONCAT_WS(' ', c.nombre, c.apellido)),
                            ''
                        ),
                        'Cliente general'
                    ) AS Cliente,
                    v.total_neto AS TotalNeto,
                    v.forma_pago AS FormaPago,
                    v.estado AS Estado,
                    v.usuario_id AS IdUsuario,
                    u.nombre AS Colaborador,
                    u.usuario AS NombreUsuario
                FROM venta v
                LEFT JOIN cliente c ON c.id_cliente = v.cliente_id
                INNER JOIN usuario u ON u.id_usuario = v.usuario_id
                WHERE UPPER(v.estado) <> 'CANCELADA'
                ORDER BY v.fecha DESC
                LIMIT @Cantidad;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Cantidad = Math.Clamp(cantidad, 1, 100)
            });

            return resultado.Select(x => (object)x);
        }

        // Ventas netas por colaborador. Devuelve una fila por usuario coincidente
        // para que la capa conversacional pueda pedir aclaración si hay homónimos.
        public async Task<IEnumerable<object>> ConsultarVentasPorColaboradorAsync(
            string colaborador,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            if (string.IsNullOrWhiteSpace(colaborador))
                return Array.Empty<object>();

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    u.id_usuario AS IdUsuario,
                    u.nombre AS Colaborador,
                    u.usuario AS NombreUsuario,
                    COUNT(v.id_venta) AS CantidadVentas,
                    COALESCE(SUM(v.total_neto), 0) AS TotalVendido,
                    MIN(v.fecha) AS PrimeraVenta,
                    MAX(v.fecha) AS UltimaVenta
                FROM usuario u
                LEFT JOIN venta v
                    ON v.usuario_id = u.id_usuario
                   AND UPPER(v.estado) <> 'CANCELADA'
                   AND v.fecha >= COALESCE(
                       CAST(@FechaInicio AS timestamp),
                       '-infinity'::timestamp
                   )
                   AND v.fecha < COALESCE(
                       CAST(@FechaFinExclusiva AS timestamp),
                       'infinity'::timestamp
                   )
                WHERE u.estado = TRUE
                  AND (
                      CAST(u.id_usuario AS TEXT) = @Colaborador
                      OR u.nombre ILIKE '%' || @Colaborador || '%'
                      OR u.usuario ILIKE '%' || @Colaborador || '%'
                  )
                GROUP BY u.id_usuario, u.nombre, u.usuario
                ORDER BY u.nombre, u.id_usuario;
                """;

            var rows = await connection.QueryAsync(sql, new
            {
                Colaborador = colaborador.Trim(),
                FechaInicio = fechaInicio?.Date,
                FechaFinExclusiva = fechaFin?.Date.AddDays(1)
            });

            return rows.Select(x => (object)x);
        }


        // Resumen general de ventas. Excluye las ventas canceladas.
        // Las fechas son opcionales: sin ellas consulta todo el historial disponible.
        public async Task<object> ConsultarResumenVentasAsync(
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            if (fechaInicio.HasValue &&
                fechaFin.HasValue &&
                fechaInicio.Value.Date > fechaFin.Value.Date)
            {
                throw new ArgumentException(
                    "La fecha inicial no puede ser posterior a la fecha final."
                );
            }

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) AS CantidadVentas,
                    COALESCE(SUM(v.total_neto), 0) AS TotalVendido,
                    COALESCE(AVG(v.total_neto), 0) AS PromedioVenta,
                    MIN(v.fecha) AS PrimeraVenta,
                    MAX(v.fecha) AS UltimaVenta
                FROM venta v
                WHERE UPPER(COALESCE(v.estado, '')) <> 'CANCELADA'
                  AND v.fecha >= COALESCE(
                      CAST(@FechaInicio AS timestamp),
                      '-infinity'::timestamp
                  )
                  AND v.fecha < COALESCE(
                      CAST(@FechaFinExclusiva AS timestamp),
                      'infinity'::timestamp
                  );
                """;

            return await connection.QuerySingleAsync(
                sql,
                new
                {
                    FechaInicio = fechaInicio?.Date,
                    FechaFinExclusiva = fechaFin?.Date.AddDays(1)
                }
            );
        }


        // Resumen de ventas agrupado por colaborador para comparar el desempeño.
        // Incluye colaboradores activos y muestra cero cuando no tienen ventas en el período.
        public async Task<IEnumerable<object>> ConsultarResumenVentasPorColaboradorAsync(
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null)
        {
            if (fechaInicio.HasValue && fechaFin.HasValue &&
                fechaInicio.Value.Date > fechaFin.Value.Date)
            {
                throw new ArgumentException(
                    "La fecha inicial no puede ser posterior a la fecha final."
                );
            }

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    u.id_usuario AS IdUsuario,
                    u.nombre AS Colaborador,
                    u.usuario AS NombreUsuario,
                    COUNT(v.id_venta) AS CantidadVentas,
                    COALESCE(SUM(v.total_neto), 0) AS TotalVendido,
                    COALESCE(AVG(v.total_neto), 0) AS PromedioVenta,
                    MIN(v.fecha) AS PrimeraVenta,
                    MAX(v.fecha) AS UltimaVenta
                FROM usuario u
                LEFT JOIN venta v
                    ON v.usuario_id = u.id_usuario
                   AND UPPER(COALESCE(v.estado, '')) <> 'CANCELADA'
                   AND v.fecha >= COALESCE(
                       CAST(@FechaInicio AS timestamp),
                       '-infinity'::timestamp
                   )
                   AND v.fecha < COALESCE(
                       CAST(@FechaFinExclusiva AS timestamp),
                       'infinity'::timestamp
                   )
                WHERE u.estado = TRUE
                GROUP BY u.id_usuario, u.nombre, u.usuario
                ORDER BY SUM(v.total_neto) DESC NULLS LAST, u.nombre;
                """;

            var filas = await connection.QueryAsync(sql, new
            {
                FechaInicio = fechaInicio?.Date,
                FechaFinExclusiva = fechaFin?.Date.AddDays(1)
            });

            return filas.Select(x => (object)x);
        }

    }
}
