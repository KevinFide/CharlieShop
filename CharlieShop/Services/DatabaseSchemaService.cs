
using Dapper;
using CharlieShop.Data;
using System.Text;

namespace CharlieShop.Services
{
    public class DatabaseSchemaService
    {
        private readonly DbConnection _dbConnection;

        // Tablas que Charlie tiene permitido consultar.
        // Las columnas sensibles o internas no se incluyen.
        private static readonly Dictionary<string, string[]> TablasPermitidas = new()
        {
            ["producto"] = new[]
            {
                "id_producto",
                "codigo",
                "nombre",
                "descripcion",
                "categoria",
                "precio_venta",
                "unidad_medida",
                "estado",
                "fecha_creacion"
            },

            ["inventario"] = new[]
            {
                "id_inventario",
                "producto_id",
                "stock_actual",
                "stock_minimo",
                "stock_maximo",
                "ubicacion",
                "fecha_actualizacion"
            },

            ["movimiento_inventario"] = new[]
            {
                "id_movimiento",
                "inventario_id",
                "tipo_movimiento",
                "cantidad",
                "fecha",
                "referencia",
                "observaciones",
                "usuario_id"
            },

            ["venta"] = new[]
            {
                "id_venta",
                "cliente_id",
                "fecha",
                "total",
                "descuento",
                "impuesto",
                "total_neto",
                "forma_pago",
                "estado",
                "usuario_id",
                "codigo_venta"
            },

            ["detalle_venta"] = new[]
            {
                "id_detalle_venta",
                "venta_id",
                "producto_id",
                "cantidad",
                "precio_unitario",
                "descuento",
                "impuesto",
                "subtotal"
            },

            ["cliente"] = new[]
            {
                "id_cliente",
                "nombre",
                "apellido",
                "fecha_registro",
                "estado"
            },

            ["cuenta_por_cobrar"] = new[]
            {
                "id_cxc",
                "cliente_id",
                "venta_id",
                "fecha",
                "fecha_vencimiento",
                "total",
                "saldo_pendiente",
                "estado"
            },

            ["pago"] = new[]
            {
                "id_pago",
                "cxc_id",
                "fecha_pago",
                "monto",
                "metodo_pago",
                "usuario_id"
            },

            ["usuario"] = new[]
            {
                "id_usuario",
                "nombre",
                "usuario",
                "rol_id",
                "estado",
                "fecha_creacion"
            },

            ["rol"] = new[]
            {
                "id_rol",
                "nombre",
                "descripcion",
                "estado"
            },

            ["notificacion"] = new[]
            {
                "id_notificacion",
                "tipo",
                "titulo",
                "fecha_creacion",
                "leida",
                "activa",
                "id_producto"
            },

            ["respaldo"] = new[]
            {
                "id_respaldo",
                "fecha_hora",
                "tipo",
                "estado",
                "observaciones",
                "usuario_id"
            }
        };

        public DatabaseSchemaService(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        /// <summary>
        /// Obtiene el esquema autorizado de PostgreSQL.
        /// Consulta las tablas y columnas que realmente existen
        /// y filtra aquellas que no están autorizadas.
        /// </summary>
        public async Task<string> ObtenerEsquemaAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = @"
                SELECT
                    c.table_name AS Tabla,
                    c.column_name AS Columna,
                    c.data_type AS TipoDato,
                    c.is_nullable AS PermiteNulos,
                    c.ordinal_position AS Posicion
                FROM information_schema.columns c
                WHERE c.table_schema = 'public'
                  AND c.table_name = ANY(@Tablas)
                ORDER BY c.table_name, c.ordinal_position;
            ";

            var columnas = await connection.QueryAsync<ColumnaSchema>(
                sql,
                new { Tablas = TablasPermitidas.Keys.ToArray() }
            );

            var columnasAutorizadas = columnas
                .Where(c =>
                    TablasPermitidas.TryGetValue(c.Tabla, out var permitidas)
                    && permitidas.Contains(c.Columna, StringComparer.OrdinalIgnoreCase)
                )
                .ToList();

            var resultado = new StringBuilder();

            resultado.AppendLine("ESQUEMA DE BASE DE DATOS DE CHARLIE SHOP");
            resultado.AppendLine();
            resultado.AppendLine("Las siguientes son las únicas tablas y columnas autorizadas para consultas.");
            resultado.AppendLine("Utiliza exclusivamente estos nombres reales.");
            resultado.AppendLine();

            foreach (var tabla in TablasPermitidas)
            {
                var columnasTabla = columnasAutorizadas
                    .Where(c => c.Tabla == tabla.Key)
                    .ToList();

                // Si la tabla no existe o no contiene columnas autorizadas,
                // no se incluye en el esquema.
                if (!columnasTabla.Any())
                    continue;

                resultado.AppendLine($"TABLA: {tabla.Key}");

                foreach (var columna in columnasTabla)
                {
                    resultado.AppendLine(
                        $"- {columna.Columna} ({columna.TipoDato})"
                    );
                }

                resultado.AppendLine();
            }

            resultado.AppendLine("RELACIONES ENTRE TABLAS:");

            resultado.AppendLine("- venta.cliente_id = cliente.id_cliente");
            resultado.AppendLine("- venta.usuario_id = usuario.id_usuario");
            resultado.AppendLine("- detalle_venta.venta_id = venta.id_venta");
            resultado.AppendLine("- detalle_venta.producto_id = producto.id_producto");
            resultado.AppendLine("- inventario.producto_id = producto.id_producto");
            resultado.AppendLine("- movimiento_inventario.inventario_id = inventario.id_inventario");
            resultado.AppendLine("- movimiento_inventario.usuario_id = usuario.id_usuario");
            resultado.AppendLine("- cuenta_por_cobrar.cliente_id = cliente.id_cliente");
            resultado.AppendLine("- cuenta_por_cobrar.venta_id = venta.id_venta");
            resultado.AppendLine("- pago.cxc_id = cuenta_por_cobrar.id_cxc");
            resultado.AppendLine("- pago.usuario_id = usuario.id_usuario");
            resultado.AppendLine("- usuario.rol_id = rol.id_rol");
            resultado.AppendLine("- notificacion.id_producto = producto.id_producto");

            resultado.AppendLine();
            resultado.AppendLine("SIGNIFICADO DE LOS DATOS Y REGLAS DE CÁLCULO:");
            resultado.AppendLine("- producto.estado = TRUE identifica productos activos; FALSE identifica productos inactivos.");
            resultado.AppendLine("- inventario.stock_actual, stock_minimo y stock_maximo son unidades físicas, no dinero.");
            resultado.AppendLine("- detalle_venta representa las líneas de cada venta; cantidad son unidades vendidas.");
            resultado.AppendLine("- detalle_venta.subtotal representa el importe de una línea de venta.");
            resultado.AppendLine("- venta.total_neto representa el importe neto de una venta completa.");
            resultado.AppendLine("- No sumes venta.total_neto después de unir una venta con varias líneas de detalle, porque duplicarías el importe.");
            resultado.AppendLine("- Para unidades vendidas por producto, suma detalle_venta.cantidad y agrupa por producto.");
            resultado.AppendLine("- Para importe por producto, suma detalle_venta.subtotal y agrupa por producto.");
            resultado.AppendLine("- Para número de ventas después de unir detalle_venta, utiliza COUNT(DISTINCT venta.id_venta).");
            resultado.AppendLine("- venta.fecha es la fecha de la venta; detalle_venta se relaciona con venta mediante venta_id.");
            resultado.AppendLine("- cliente contiene nombre y apellido; relaciona cliente con venta mediante cliente_id.");
            resultado.AppendLine("- Los campos monetarios están expresados en colones costarricenses (CRC).");
            resultado.AppendLine("- No expongas costos internos ni información privada de clientes o usuarios.");

            resultado.AppendLine("- producto.precio_venta es el precio de venta al público de cada producto; no lo confundas con un costo interno.");
            resultado.AppendLine("- inventario.producto_id relaciona cada registro de inventario con producto.id_producto.");
            resultado.AppendLine("- LEFT JOIN inventario i ON i.producto_id = p.id_producto permite consultar productos aunque no tengan fila de inventario; usa COALESCE(i.stock_actual, 0) para tratar la ausencia de inventario como cero existencias.");
            resultado.AppendLine("- Solo considera producto.estado = TRUE para preguntas normales de catálogo e inventario; consulta inactivos únicamente si el usuario los solicita expresamente.");
            resultado.AppendLine("- Stock agotado: COALESCE(i.stock_actual, 0) <= 0.");
            resultado.AppendLine("- Stock bajo: COALESCE(i.stock_minimo, 0) > 0 AND COALESCE(i.stock_actual, 0) > 0 AND COALESCE(i.stock_actual, 0) <= i.stock_minimo. No mezcles agotados con stock bajo cuando se soliciten por separado.");
            resultado.AppendLine("- Disponible: COALESCE(i.stock_actual, 0) > 0 y, si existe stock_minimo mayor que cero, stock_actual > stock_minimo. Si stock_minimo es cero, cualquier stock_actual positivo está disponible.");
            resultado.AppendLine("- Para listar productos agotados, stock bajo o disponibles, devuelve nombre, codigo, stock_actual y stock_minimo; si aplica, incluye precio_venta.");
            resultado.AppendLine("- Para cantidad de productos agotados, stock bajo o disponibles, utiliza COUNT(*) con los filtros definidos; no cuentes filas de movimientos.");
            resultado.AppendLine("- Para unidades totales disponibles, utiliza SUM(GREATEST(COALESCE(i.stock_actual, 0), 0)) sobre productos activos.");
            resultado.AppendLine("- Para el producto más caro o más barato, ordena producto.precio_venta DESC o ASC respectivamente, filtra precio_venta IS NOT NULL y devuelve nombre y precio_venta.");
            resultado.AppendLine("- No inventes un umbral de stock bajo: utiliza el valor registrado en inventario.stock_minimo.");

            resultado.AppendLine("- venta.estado almacena el estado de cada venta. Cuando el usuario mencione un estado, compara el texto sin distinguir mayúsculas/minúsculas ni espacios al inicio o al final.");
            resultado.AppendLine("- Los valores reales de venta.estado son EN_PROCESO y FINALIZADA.");
            resultado.AppendLine("- Para identificar ventas en proceso, utiliza UPPER(BTRIM(venta.estado)) = 'EN_PROCESO'.");
            resultado.AppendLine("- Para identificar ventas finalizadas, utiliza UPPER(BTRIM(venta.estado)) = 'FINALIZADA'.");
            resultado.AppendLine("- Los estados se almacenan con guion bajo; nunca reemplaces EN_PROCESO por 'en proceso'.");
            resultado.AppendLine("- La pantalla de historial de ventas muestra venta.total_neto y venta.estado; para contar ventas por estado consulta directamente la tabla venta, sin unir detalle_venta.");
            resultado.AppendLine("- Si una pregunta pide el producto más caro, el precio más alto o un ranking por precio, ordena producto.precio_venta de mayor a menor y devuelve tanto producto.nombre como producto.precio_venta.");
            resultado.AppendLine("- Si una pregunta pide el producto más barato, ordena producto.precio_venta de menor a mayor y devuelve tanto producto.nombre como producto.precio_venta.");
            resultado.AppendLine("- Para rankings o comparaciones, incluye siempre en el SELECT el valor numérico que justifica el resultado (precio, cantidad, subtotal, total_neto o saldo_pendiente, según corresponda). No devuelvas únicamente nombres si la pregunta requiere comparar valores.");
            resultado.AppendLine("- Excluye valores NULL del campo usado para ordenar o calcular máximos, mínimos y promedios.");
            resultado.AppendLine("- Para contar ventas, utiliza COUNT(*) sobre venta. Para contar ventas de un estado, aplica el filtro sobre venta.estado.");
            resultado.AppendLine("- Si el usuario pregunta cuántas ventas están en proceso, devuelve un conteo numérico con un alias claro, por ejemplo total_ventas.");
            resultado.AppendLine("- No interpretes una lista vacía como prueba de que no existen registros si la consulta utilizó un filtro de estado que podría no coincidir; revisa la normalización del texto del estado.");

            resultado.AppendLine();
            resultado.AppendLine("EJEMPLOS DE CONSULTAS CORRECTAS:");
            resultado.AppendLine("Pregunta: ¿Cuál es el producto más caro?");
            resultado.AppendLine("SQL: SELECT nombre, precio_venta FROM producto WHERE precio_venta IS NOT NULL ORDER BY precio_venta DESC LIMIT 1;");
            resultado.AppendLine("Pregunta: ¿Cuáles son los 5 productos más caros?");
            resultado.AppendLine("SQL: SELECT nombre, precio_venta FROM producto WHERE precio_venta IS NOT NULL ORDER BY precio_venta DESC LIMIT 5;");
            resultado.AppendLine("Pregunta: ¿Cuántas ventas están en proceso?");
            resultado.AppendLine("SQL: SELECT COUNT(*) AS total_ventas FROM venta WHERE UPPER(BTRIM(estado)) = 'EN_PROCESO';");
            resultado.AppendLine("Pregunta: ¿Cuántas ventas están finalizadas?");
            resultado.AppendLine("SQL: SELECT COUNT(*) AS total_ventas FROM venta WHERE UPPER(BTRIM(estado)) = 'FINALIZADA';");
            resultado.AppendLine("Pregunta: Muéstrame las ventas en proceso.");
            resultado.AppendLine("SQL: SELECT id_venta, codigo_venta, fecha, total_neto, estado FROM venta WHERE UPPER(BTRIM(estado)) = 'EN_PROCESO' ORDER BY fecha DESC LIMIT 100;");

            resultado.AppendLine("Pregunta: ¿Qué productos están agotados?");
            resultado.AppendLine("SQL: SELECT p.nombre, p.codigo, COALESCE(i.stock_actual, 0) AS stock_actual, COALESCE(i.stock_minimo, 0) AS stock_minimo FROM producto p LEFT JOIN inventario i ON i.producto_id = p.id_producto WHERE p.estado = TRUE AND COALESCE(i.stock_actual, 0) <= 0 ORDER BY p.nombre LIMIT 100;");
            resultado.AppendLine("Pregunta: ¿Qué productos tienen stock bajo?");
            resultado.AppendLine("SQL: SELECT p.nombre, p.codigo, i.stock_actual, i.stock_minimo FROM producto p LEFT JOIN inventario i ON i.producto_id = p.id_producto WHERE p.estado = TRUE AND COALESCE(i.stock_minimo, 0) > 0 AND COALESCE(i.stock_actual, 0) > 0 AND COALESCE(i.stock_actual, 0) <= i.stock_minimo ORDER BY i.stock_actual ASC, p.nombre LIMIT 100;");
            resultado.AppendLine("Pregunta: ¿Qué productos están disponibles?");
            resultado.AppendLine("SQL: SELECT p.nombre, p.codigo, COALESCE(i.stock_actual, 0) AS stock_actual, COALESCE(i.stock_minimo, 0) AS stock_minimo, p.precio_venta FROM producto p LEFT JOIN inventario i ON i.producto_id = p.id_producto WHERE p.estado = TRUE AND COALESCE(i.stock_actual, 0) > 0 AND (COALESCE(i.stock_minimo, 0) = 0 OR COALESCE(i.stock_actual, 0) > i.stock_minimo) ORDER BY p.nombre LIMIT 100;");
            resultado.AppendLine("Pregunta: ¿Cuál es el producto más caro?");
            resultado.AppendLine("SQL: SELECT nombre, precio_venta FROM producto WHERE estado = TRUE AND precio_venta IS NOT NULL ORDER BY precio_venta DESC LIMIT 1;");
            resultado.AppendLine("Pregunta: ¿Cuál es el producto más barato?");
            resultado.AppendLine("SQL: SELECT nombre, precio_venta FROM producto WHERE estado = TRUE AND precio_venta IS NOT NULL ORDER BY precio_venta ASC LIMIT 1;");

            resultado.AppendLine("Pregunta: ¿Cuánto hemos vendido en total?");
            resultado.AppendLine("SQL: SELECT COALESCE(SUM(total_neto), 0) AS total_vendido FROM venta;");

            resultado.AppendLine();
            resultado.AppendLine("REGLAS PARA GENERAR SQL Y RESPONDER:");
            resultado.AppendLine("- Utiliza únicamente las tablas y columnas indicadas.");
            resultado.AppendLine("- No inventes nombres de columnas, relaciones ni valores de estado.");
            resultado.AppendLine("- Genera consultas SELECT válidas para PostgreSQL.");
            resultado.AppendLine("- Las consultas deben ser exclusivamente de lectura.");
            resultado.AppendLine("- No intentes modificar información de la base de datos.");
            resultado.AppendLine("- Asegúrate de seleccionar todos los campos necesarios para responder la pregunta, incluyendo los valores numéricos que fundamentan una comparación.");
            resultado.AppendLine("- No afirmes que un producto es el más caro si el resultado no incluye su precio.");
            resultado.AppendLine("- No afirmes que no existen ventas de un estado si no has aplicado correctamente el filtro sobre venta.estado.");
            resultado.AppendLine("- Si el resultado contiene un conteo igual a cero, informa cero; si la consulta devuelve una lista vacía, no inventes registros ni conteos.");

            return resultado.ToString();
        }

        private class ColumnaSchema
        {
            public string Tabla { get; set; } = string.Empty;
            public string Columna { get; set; } = string.Empty;
            public string TipoDato { get; set; } = string.Empty;
            public string PermiteNulos { get; set; } = string.Empty;
            public int Posicion { get; set; }
        }
    }
}
