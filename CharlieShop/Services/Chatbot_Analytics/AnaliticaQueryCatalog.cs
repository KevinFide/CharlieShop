using System;
using System.Collections.Generic;

namespace CharlieShop.Services.Chatbot_Analytics
{
    /// <summary>
    /// Catálogo cerrado de consultas analíticas. No acepta SQL generado por el usuario o por el modelo.
    /// </summary>
    public static class AnaliticaQueryCatalog
    {
        private static readonly IReadOnlyDictionary<string, string> Consultas =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["producto_mas_caro"] = """
                    SELECT p.id_producto AS "IdProducto",
                           p.codigo AS "Codigo",
                           p.nombre AS "Producto",
                           p.precio_venta AS "Precio"
                    FROM public.producto p
                    WHERE p.estado = TRUE
                    ORDER BY p.precio_venta DESC, p.nombre
                    LIMIT 1;
                    """,

                ["producto_mas_barato"] = """
                    SELECT p.id_producto AS "IdProducto",
                           p.codigo AS "Codigo",
                           p.nombre AS "Producto",
                           p.precio_venta AS "Precio"
                    FROM public.producto p
                    WHERE p.estado = TRUE
                    ORDER BY p.precio_venta ASC, p.nombre
                    LIMIT 1;
                    """,

                ["productos_mas_vendidos"] = """
                    SELECT p.id_producto AS "IdProducto",
                           p.codigo AS "Codigo",
                           p.nombre AS "Producto",
                           SUM(dv.cantidad) AS "UnidadesVendidas",
                           SUM(dv.subtotal) AS "ImporteVendido"
                    FROM public.detalle_venta dv
                    INNER JOIN public.venta v ON v.id_venta = dv.venta_id
                    INNER JOIN public.producto p ON p.id_producto = dv.producto_id
                    WHERE v.estado = 'FINALIZADA'
                      AND v.fecha >= COALESCE(
                          CAST(@FechaInicio AS timestamp),
                          '-infinity'::timestamp
                      )
                      AND v.fecha < COALESCE(
                          CAST(@FechaFinExclusive AS timestamp),
                          'infinity'::timestamp
                      )
                    GROUP BY p.id_producto, p.codigo, p.nombre
                    ORDER BY SUM(dv.cantidad) DESC, p.nombre
                    LIMIT @Limite;
                    """,

                ["ventas_periodo"] = """
                    SELECT COUNT(*) AS "CantidadVentas",
                           COALESCE(SUM(v.total_neto), 0) AS "TotalVendido",
                           COALESCE(AVG(v.total_neto), 0) AS "PromedioVenta"
                    FROM public.venta v
                    WHERE v.estado = 'FINALIZADA'
                      AND v.fecha >= COALESCE(
                          CAST(@FechaInicio AS timestamp),
                          '-infinity'::timestamp
                      )
                      AND v.fecha < COALESCE(
                          CAST(@FechaFinExclusive AS timestamp),
                          'infinity'::timestamp
                      );
                    """,

                ["saldo_pendiente"] = """
                    SELECT COUNT(*) AS "CantidadCuentas",
                           COALESCE(SUM(c.saldo_pendiente), 0) AS "SaldoPendiente"
                    FROM public.cuenta_por_cobrar c
                    WHERE c.saldo_pendiente > 0
                      AND c.estado IN ('PENDIENTE', 'PARCIAL', 'VENCIDA');
                    """,

                ["clientes_mas_compras"] = """
                    SELECT c.id_cliente AS "IdCliente",
                           CONCAT(c.nombre, ' ', c.apellido) AS "Cliente",
                           COUNT(DISTINCT v.id_venta) AS "CantidadCompras",
                           COALESCE(SUM(v.total_neto), 0) AS "TotalComprado"
                    FROM public.cliente c
                    INNER JOIN public.venta v ON v.cliente_id = c.id_cliente
                    WHERE v.estado = 'FINALIZADA'
                      AND v.fecha >= COALESCE(
                          CAST(@FechaInicio AS timestamp),
                          '-infinity'::timestamp
                      )
                      AND v.fecha < COALESCE(
                          CAST(@FechaFinExclusive AS timestamp),
                          'infinity'::timestamp
                      )
                    GROUP BY c.id_cliente, c.nombre, c.apellido
                    ORDER BY COUNT(DISTINCT v.id_venta) DESC, "TotalComprado" DESC
                    LIMIT @Limite;
                    """,

                ["ventas_por_mes"] = """
                    SELECT DATE_TRUNC('month', v.fecha)::date AS "Mes",
                           COUNT(*) AS "CantidadVentas",
                           COALESCE(SUM(v.total_neto), 0) AS "TotalVendido"
                    FROM public.venta v
                    WHERE v.estado = 'FINALIZADA'
                      AND v.fecha >= COALESCE(
                          CAST(@FechaInicio AS timestamp),
                          '-infinity'::timestamp
                      )
                      AND v.fecha < COALESCE(
                          CAST(@FechaFinExclusive AS timestamp),
                          'infinity'::timestamp
                      )
                    GROUP BY DATE_TRUNC('month', v.fecha)
                    ORDER BY DATE_TRUNC('month', v.fecha);
                    """,

                ["productos_menor_rotacion"] = """
                    SELECT p.id_producto AS "IdProducto",
                           p.codigo AS "Codigo",
                           p.nombre AS "Producto",
                           COALESCE(SUM(dv.cantidad), 0) AS "UnidadesVendidas"
                    FROM public.producto p
                    LEFT JOIN public.detalle_venta dv ON dv.producto_id = p.id_producto
                    LEFT JOIN public.venta v
                           ON v.id_venta = dv.venta_id
                          AND v.estado = 'FINALIZADA'
                          AND v.fecha >= CAST(@FechaInicio AS timestamp)
                          AND v.fecha < CAST(@FechaFinExclusive AS timestamp)
                    WHERE p.estado = TRUE
                    GROUP BY p.id_producto, p.codigo, p.nombre
                    ORDER BY COALESCE(SUM(
                        CASE WHEN v.id_venta IS NOT NULL THEN dv.cantidad ELSE 0 END
                    ), 0) ASC, p.nombre
                    LIMIT @Limite;
                    """
            };

        public static string Obtener(string clave)
        {
            if (string.IsNullOrWhiteSpace(clave) || !Consultas.TryGetValue(clave, out var sql))
                throw new ArgumentException("La consulta analítica solicitada no existe en el catálogo.", nameof(clave));

            return sql;
        }

        public static bool Existe(string clave) =>
            !string.IsNullOrWhiteSpace(clave) && Consultas.ContainsKey(clave);
    }
}
