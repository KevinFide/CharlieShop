
using CharlieShop.Data;
using CharlieShop.Models;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class ProductoTools
    {
        private readonly DbConnection _dbConnection;

        public ProductoTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        // Buscar productos por coincidencia exacta, parcial o por palabras.
        public async Task<IEnumerable<Producto>> BuscarProductosAsync(
            string? busqueda = null,
            string? categoria = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.imagen_url AS ImagenUrl,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.descripcion AS Descripcion,
                    p.categoria AS Categoria,
                    p.precio_venta AS PrecioVenta,
                    p.unidad_medida AS UnidadMedida,
                    p.estado AS Estado,
                    p.fecha_creacion AS FechaCreacion,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = TRUE
                  AND (
                      @Busqueda IS NULL
                      OR p.nombre ILIKE '%' || @Busqueda || '%'
                      OR p.codigo ILIKE '%' || @Busqueda || '%'
                      OR p.categoria ILIKE '%' || @Busqueda || '%'
                      OR EXISTS (
                          SELECT 1
                          FROM unnest(regexp_split_to_array(trim(@Busqueda), '\s+')) AS palabra
                          WHERE length(palabra) >= 2
                            AND (p.nombre ILIKE '%' || palabra || '%'
                                 OR p.codigo ILIKE '%' || palabra || '%'
                                 OR COALESCE(p.categoria, '') ILIKE '%' || palabra || '%')
                      )
                  )
                  AND (@Categoria IS NULL OR p.categoria ILIKE '%' || @Categoria || '%')
                ORDER BY
                    CASE WHEN lower(p.nombre) = lower(@Busqueda) THEN 0
                         WHEN p.nombre ILIKE '%' || @Busqueda || '%' THEN 1
                         WHEN p.codigo ILIKE '%' || @Busqueda || '%' THEN 2
                         ELSE 3 END,
                    p.nombre;
                """;

            return await connection.QueryAsync<Producto>(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda)
                    ? null : busqueda.Trim(),

                Categoria = string.IsNullOrWhiteSpace(categoria)
                    ? null : categoria.Trim()
            });
        }


        // Consulta explícita de productos inactivos. No se mezclan con el catálogo activo.
        public async Task<IEnumerable<Producto>> BuscarProductosInactivosAsync(
            string? busqueda = null,
            string? categoria = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.imagen_url AS ImagenUrl,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.descripcion AS Descripcion,
                    p.categoria AS Categoria,
                    p.precio_venta AS PrecioVenta,
                    p.unidad_medida AS UnidadMedida,
                    p.estado AS Estado,
                    p.fecha_creacion AS FechaCreacion,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo
                FROM producto p
                LEFT JOIN inventario i ON i.producto_id = p.id_producto
                WHERE p.estado = FALSE
                  AND (@Busqueda IS NULL
                       OR p.nombre ILIKE '%' || @Busqueda || '%'
                       OR p.codigo ILIKE '%' || @Busqueda || '%')
                  AND (@Categoria IS NULL OR p.categoria ILIKE @Categoria)
                ORDER BY p.nombre;
                """;

            return await connection.QueryAsync<Producto>(sql, new
            {
                Busqueda = string.IsNullOrWhiteSpace(busqueda) ? null : busqueda.Trim(),
                Categoria = string.IsNullOrWhiteSpace(categoria) ? null : categoria.Trim()
            });
        }

        // Obtener un único producto por coincidencia exacta o parcial.
        public async Task<Producto?> ObtenerProductoAsync(string criterio)
        {
            var productos = await BuscarProductosAsync(criterio);

            var resultados = productos.ToList();

            if (resultados.Count == 1)
                return resultados[0];

            return resultados
                .FirstOrDefault(p =>
                    string.Equals(
                        p.Nombre,
                        criterio.Trim(),
                        StringComparison.OrdinalIgnoreCase
                    ));
        }

        // Obtener un producto activo por ID.
        public async Task<Producto?> ObtenerProductoPorIdAsync(
            int idProducto)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    p.id_producto AS IdProducto,
                    p.imagen_url AS ImagenUrl,
                    p.codigo AS Codigo,
                    p.nombre AS Nombre,
                    p.descripcion AS Descripcion,
                    p.categoria AS Categoria,
                    p.precio_venta AS PrecioVenta,
                    p.unidad_medida AS UnidadMedida,
                    p.estado AS Estado,
                    p.fecha_creacion AS FechaCreacion,
                    COALESCE(i.stock_actual, 0) AS StockActual,
                    COALESCE(i.stock_minimo, 0) AS StockMinimo
                FROM producto p
                LEFT JOIN inventario i
                    ON i.producto_id = p.id_producto
                WHERE p.id_producto = @IdProducto
                  AND p.estado = TRUE;
                """;

            return await connection.QueryFirstOrDefaultAsync<Producto>(
                sql,
                new { IdProducto = idProducto }
            );
        }
    }
}
