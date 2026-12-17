
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class InventarioTools
    {
        private readonly DbConnection _dbConnection;

        public InventarioTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        // Consultar existencias de productos activos.
        public async Task<IEnumerable<object>> ConsultarExistenciasAsync(
            string? busqueda = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.categoria AS Categoria,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo,
                    i.stock_maximo AS StockMaximo,
                    i.ubicacion AS Ubicacion,
                    i.fecha_actualizacion AS FechaActualizacion
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = TRUE
                  AND (
                      @Busqueda IS NULL
                      OR p.nombre ILIKE '%' || @Busqueda || '%'
                      OR p.codigo ILIKE '%' || @Busqueda || '%'
                      OR COALESCE(p.categoria, '') ILIKE '%' || @Busqueda || '%'
                  )
                ORDER BY
                    CASE
                        WHEN LOWER(p.nombre) = LOWER(@Busqueda) THEN 0
                        WHEN p.nombre ILIKE @Busqueda || '%' THEN 1
                        WHEN p.codigo ILIKE @Busqueda || '%' THEN 2
                        ELSE 3
                    END,
                    p.nombre
                LIMIT 50;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null
                    : busqueda.Trim()
            });

            return resultado.Select(x => (object)x);
        }

        // Consultar productos activos con stock bajo.
        public async Task<IEnumerable<object>> ConsultarStockBajoAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.descripcion AS Descripcion,
                    p.categoria AS Categoria,
                    p.unidad_medida AS UnidadMedida,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo,
                    i.stock_maximo AS StockMaximo,
                    i.ubicacion AS Ubicacion,
                    i.fecha_actualizacion AS FechaActualizacion
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = TRUE
                  AND COALESCE(i.stock_minimo, 0) > 0
                  AND COALESCE(i.stock_actual, 0) <= i.stock_minimo
                ORDER BY COALESCE(i.stock_actual, 0) ASC, p.nombre;
                """;

            var resultado = await connection.QueryAsync(sql);
            return resultado.Select(x => (object)x);
        }


        // Productos activos con existencias mayores que cero y por encima del mínimo.
        public async Task<IEnumerable<object>> ConsultarDisponiblesAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.categoria AS Categoria,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo,
                    i.stock_maximo AS StockMaximo,
                    p.precio_venta AS PrecioVenta,
                    i.ubicacion AS Ubicacion
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = TRUE
                  AND COALESCE(i.stock_actual, 0) > 0
                  AND (
                      COALESCE(i.stock_minimo, 0) = 0
                      OR COALESCE(i.stock_actual, 0) > COALESCE(i.stock_minimo, 0)
                  )
                ORDER BY p.nombre;
                """;

            var resultado = await connection.QueryAsync(sql);
            return resultado.Select(x => (object)x);
        }

        // Resumen numérico del inventario. Los grupos son mutuamente excluyentes:
        // agotados (stock <= 0), bajo (0 < stock <= mínimo) y disponibles (stock > mínimo
        // o mínimo igual a cero). El total de unidades suma stock_actual de productos activos.
        public async Task<object> ObtenerResumenExistenciasAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) FILTER (
                        WHERE COALESCE(i.stock_actual, 0) <= 0
                    ) AS ProductosAgotados,
                    COUNT(*) FILTER (
                        WHERE COALESCE(i.stock_minimo, 0) > 0
                          AND COALESCE(i.stock_actual, 0) > 0
                          AND COALESCE(i.stock_actual, 0) <= i.stock_minimo
                    ) AS ProductosStockBajo,
                    COUNT(*) FILTER (
                        WHERE COALESCE(i.stock_actual, 0) > 0
                          AND (
                              COALESCE(i.stock_minimo, 0) = 0
                              OR COALESCE(i.stock_actual, 0) > COALESCE(i.stock_minimo, 0)
                          )
                    ) AS ProductosDisponibles,
                    COALESCE(SUM(GREATEST(COALESCE(i.stock_actual, 0), 0)), 0) AS UnidadesEnExistencia
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = TRUE;
                """;

            return await connection.QueryFirstAsync(sql);
        }

        // Consultar productos activos agotados.
        public async Task<IEnumerable<object>> ConsultarAgotadosAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.categoria AS Categoria,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo,
                    i.stock_maximo AS StockMaximo,
                    i.ubicacion AS Ubicacion,
                    i.fecha_actualizacion AS FechaActualizacion,
                    p.unidad_medida AS UnidadMedida
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = TRUE
                  AND COALESCE(i.stock_actual, 0) <= 0
                ORDER BY p.nombre;
                """;

            var resultado = await connection.QueryAsync(sql);

            return resultado.Select(x => (object)x);
        }
    }
}
