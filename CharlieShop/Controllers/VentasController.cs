using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Security.Claims;
using System.Text.Json;
using CharlieShop.Data;
using CharlieShop.Models;
using CharlieShop.Services;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace CharlieShop.Controllers
{
    [Authorize]
    public class VentasController : Controller
    {
        private readonly DbConnection _dbConnection;
        private readonly EmailService _emailService;

        private readonly JsonSerializerOptions _jsonOptions =
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

        public VentasController(
            DbConnection dbConnection,
            EmailService emailService)
        {
            _dbConnection = dbConnection;
            _emailService = emailService;
        }

        // GET: /Ventas
        [HttpGet]
        public IActionResult Index()
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                var usuarioIdClaim =
                    User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                if (!int.TryParse(usuarioIdClaim, out int usuarioId))
                {
                    return Unauthorized();
                }

                bool esAdministrador =
                    User.IsInRole("ADMINISTRADOR");

                var fila = connection.QuerySingle(
                    @"CALL sp_consultar_historial_ventas(
                        @p_usuario_id,
                        @p_es_administrador,
                        NULL
                    )",
                    new
                    {
                        p_usuario_id = usuarioId,
                        p_es_administrador = esAdministrador
                    },
                    commandType: CommandType.Text
                );

                string? json = Convert.ToString(fila.o_ventas);

                var ventas = string.IsNullOrWhiteSpace(json)
                    ? new List<HistorialVentaViewModel>()
                    : JsonSerializer.Deserialize<List<HistorialVentaViewModel>>(
                        json,
                        _jsonOptions
                    ) ?? new List<HistorialVentaViewModel>();

                return View(ventas);
            }
            catch (PostgresException)
            {
                ViewBag.ErrorHistorial =
                    "No fue posible consultar el historial de ventas. " +
                    "Verifique el procedimiento almacenado y la conexión " +
                    "con la base de datos.";

                return View(new List<HistorialVentaViewModel>());
            }
            catch (Exception)
            {
                ViewBag.ErrorHistorial =
                    "Ocurrió un error al cargar el historial de ventas.";

                return View(new List<HistorialVentaViewModel>());
            }
        }

        // GET: /Ventas/Detalle/VEN000001
        [HttpGet]
        public IActionResult Detalle(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return BadRequest(
                    "El identificador de la venta no es válido."
                );
            }

            var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(claimId, out int usuarioId))
            {
                return Unauthorized();
            }

            bool esAdministrador = User.IsInRole("ADMINISTRADOR");

            try
            {
                using var connection = _dbConnection.CreateConnection();

                id = id.Trim().ToUpperInvariant();

                // Compatibilidad con enlaces numericos anteriores.

                if (int.TryParse(id, out int idInterno))
                {
                    if (idInterno <= 0)
                    {
                        return BadRequest(
                            "El identificador de la venta no es valido.");
                    }

                    string? codigo =
                        connection.QuerySingleOrDefault<string>(
                            @"SELECT codigo_venta
                              FROM public.venta
                              WHERE id_venta = @IdVenta;",
                            new { IdVenta = idInterno });

                    if (string.IsNullOrWhiteSpace(codigo))
                    {
                        return NotFound();
                    }

                    return RedirectToAction(
                        nameof(Detalle),
                        new { id = codigo });
                }


                var venta = connection.QuerySingleOrDefault<
                    ConsultaDetalleVentaViewModel>(
                    @"
                    SELECT
                        v.id_venta AS IdVenta,
                        v.codigo_venta AS CodigoVenta,
                        v.codigo_comprobante AS CodigoComprobante,
                        v.fecha AS Fecha,
                        NULLIF(
                            BTRIM(
                                CONCAT_WS(
                                    ' ',
                                    c.nombre,
                                    c.apellido
                                )
                            ),
                            ''
                        ) AS NombreCliente,
                        u.nombre AS NombreVendedor,
                        v.total AS Total,
                        v.descuento AS Descuento,
                        v.impuesto AS Impuesto,
                        v.total_neto AS TotalNeto,
                        v.forma_pago AS FormaPago,
                        v.estado AS Estado
                    FROM venta v
                    LEFT JOIN cliente c
                        ON c.id_cliente = v.cliente_id
                    LEFT JOIN usuario u
                        ON u.id_usuario = v.usuario_id
WHERE v.codigo_venta = @CodigoVenta
                      AND (@EsAdministrador = TRUE OR v.usuario_id = @UsuarioId);
                    ",
                    new
                    {
                        CodigoVenta = id,
                        UsuarioId = usuarioId,
                        EsAdministrador = esAdministrador
                    }
                );

                if (venta == null)
                {
                    return NotFound(
                        $"La venta #{id} no fue encontrada."
                    );
                }

                var productos = connection.Query<
                    ProductoConsultaDetalleVentaViewModel>(
                    @"
                    SELECT
                        dv.id_detalle_venta AS IdDetalleVenta,
                        dv.producto_id AS IdProducto,
                        p.codigo AS CodigoProducto,
                        p.nombre AS NombreProducto,
                        dv.cantidad AS Cantidad,
                        dv.precio_unitario AS PrecioUnitario,
                        dv.descuento AS Descuento,
                        dv.impuesto AS Impuesto,
                        dv.subtotal AS Subtotal
                    FROM detalle_venta dv
                    LEFT JOIN producto p
                        ON p.id_producto = dv.producto_id
                    WHERE dv.venta_id = @IdVenta
                    ORDER BY dv.id_detalle_venta;
                    ",
                    new { IdVenta = venta.IdVenta }
                ).ToList();

                venta.Productos = productos;

                return View(venta);
            }
            catch (PostgresException)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "Ocurrió un error al consultar el detalle de la venta."
                );
            }
            catch (Exception)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "No fue posible cargar el detalle de la venta."
                );
            }
        }

        // =====================================================
        // GET: /Ventas/Comprobante/CMP000001
        // =====================================================

        [HttpGet]
        [ResponseCache(
            Duration = 0,
            Location = ResponseCacheLocation.None,
            NoStore = true)]
        public IActionResult Comprobante(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            id = id.Trim().ToUpperInvariant();

            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                var claimId =
                    User.FindFirstValue(
                        ClaimTypes.NameIdentifier);

                if (!int.TryParse(
                    claimId,
                    out int usuarioId))
                {
                    return Unauthorized();
                }

                bool esAdministrador =
                    User.IsInRole("ADMINISTRADOR");

                var comprobante =
                    connection.QuerySingleOrDefault<
                        ConsultaDetalleVentaViewModel>(
                        @"
                        SELECT
                            v.id_venta AS IdVenta,
                            v.codigo_venta AS CodigoVenta,
                            v.codigo_comprobante AS CodigoComprobante,
                            v.fecha AS Fecha,
                            NULLIF(
                                BTRIM(
                                    CONCAT_WS(
                                        ' ',
                                        c.nombre,
                                        c.apellido
                                    )
                                ),
                                ''
                            ) AS NombreCliente,
                            u.nombre AS NombreVendedor,
                            v.total AS Total,
                            v.descuento AS Descuento,
                            v.impuesto AS Impuesto,
                            v.total_neto AS TotalNeto,
                            v.forma_pago AS FormaPago,
                            v.estado AS Estado

                        FROM public.venta v

                        LEFT JOIN public.cliente c
                            ON c.id_cliente = v.cliente_id

                        LEFT JOIN public.usuario u
                            ON u.id_usuario = v.usuario_id

                        WHERE v.codigo_comprobante = @Codigo

                          AND (
                              @EsAdministrador = TRUE
                              OR v.usuario_id = @UsuarioId
                          );
                        ",
                        new
                        {
                            Codigo = id,
                            EsAdministrador = esAdministrador,
                            UsuarioId = usuarioId
                        }
                    );

                if (comprobante == null)
                {
                    return NotFound(
                        "No se encontro el comprobante solicitado.");
                }

                comprobante.Productos =
                    connection.Query<
                        ProductoConsultaDetalleVentaViewModel>(
                        @"
                        SELECT
                            dv.id_detalle_venta AS IdDetalleVenta,
                            dv.producto_id AS IdProducto,
                            p.codigo AS CodigoProducto,
                            p.nombre AS NombreProducto,
                            dv.cantidad AS Cantidad,
                            dv.precio_unitario AS PrecioUnitario,
                            dv.descuento AS Descuento,
                            dv.impuesto AS Impuesto,
                            dv.subtotal AS Subtotal

                        FROM public.detalle_venta dv

                        LEFT JOIN public.producto p
                            ON p.id_producto = dv.producto_id

                        WHERE dv.venta_id = @IdVenta

                        ORDER BY dv.id_detalle_venta;
                        ",
                        new
                        {
                            IdVenta = comprobante.IdVenta
                        }
                    ).ToList();

                return View(
                    "Comprobante",
                    comprobante);
            }
            catch (Exception)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "No fue posible consultar el comprobante.");
            }
        }

        // POST: /Ventas/Cancelar
        [HttpPost]
        [Authorize(Roles = "ADMINISTRADOR")]
        [ValidateAntiForgeryToken]
        public IActionResult Cancelar(int id, string? motivo)
        {
            if (id <= 0)
            {
                TempData["ErrorCancelacion"] =
                    "El identificador de la venta no es válido.";

                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(motivo))
            {
                TempData["ErrorCancelacion"] =
                    "Debe indicar el motivo de la anulación.";

                return RedirectToAction(nameof(Detalle), new { id });
            }

            motivo = motivo.Trim();

            if (motivo.Length > 500)
            {
                TempData["ErrorCancelacion"] =
                    "El motivo de la anulación no puede superar los 500 caracteres.";

                return RedirectToAction(nameof(Detalle), new { id });
            }

            var claimId =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(claimId, out int usuarioId))
            {
                return Unauthorized();
            }

            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                var fila = connection.QuerySingle(
                    @"CALL public.sp_cancelar_venta(
                        @p_id_venta,
                        @p_usuario_id,
                        CAST(@p_motivo AS VARCHAR),
                        NULL::VARCHAR
                    )",
                    new
                    {
                        p_id_venta = id,
                        p_usuario_id = usuarioId,
                        p_motivo = motivo
                    },
                    commandType: CommandType.Text
                );

                string resultado =
                    Convert.ToString(fila.o_resultado)
                    ?? string.Empty;

                switch (resultado)
                {
                    case "OK":
                        TempData["MensajeCancelacion"] =
                            "La venta fue cancelada y las existencias fueron restituidas.";
                        break;

                    case "MOTIVO_REQUERIDO":
                        TempData["ErrorCancelacion"] =
                            "Debe indicar el motivo de la anulación.";
                        break;

                    case "MOTIVO_INVALIDO":
                        TempData["ErrorCancelacion"] =
                            "El motivo de la anulación no es válido.";
                        break;

                    case "CON_ABONOS":
                        TempData["ErrorCancelacion"] =
                            "No se puede anular esta venta porque su cuenta por cobrar ya tiene abonos registrados. Gestione primero el reembolso.";
                        break;

                    case "YA_CANCELADA":
                        TempData["ErrorCancelacion"] =
                            "Esta venta ya se encuentra cancelada.";
                        break;

                    case "NO_ENCONTRADA":
                        TempData["ErrorCancelacion"] =
                            "No se encontró la venta que intenta cancelar.";
                        break;

                    case "ESTADO_NO_PERMITIDO":
                        TempData["ErrorCancelacion"] =
                            "El estado actual de la venta no permite su anulación.";
                        break;

                    default:
                        TempData["ErrorCancelacion"] =
                            "No fue posible cancelar la venta. Resultado: "
                            + resultado;
                        break;
                }

                return RedirectToAction(nameof(Detalle), new { id });
            }
            catch (PostgresException)
            {
                TempData["ErrorCancelacion"] =
                    "Ocurrió un error en la base de datos al intentar cancelar la venta. No se confirmó ningún cambio.";

                return RedirectToAction(nameof(Detalle), new { id });
            }
            catch (Exception)
            {
                TempData["ErrorCancelacion"] =
                    "Ocurrió un error al intentar cancelar la venta.";

                return RedirectToAction(nameof(Detalle), new { id });
            }
        }

        // GET: /Ventas/Crear
        [HttpGet]
        public IActionResult Crear()
        {
            var model = new CrearVentaViewModel();

            if (TempData["VentaExitosa"] != null)
            {
                model.Mensaje =
                    TempData["VentaExitosa"]?.ToString();
            }

            if (TempData["IdVenta"] != null)
            {
                model.IdVentaRegistrada =
                    Convert.ToInt32(TempData["IdVenta"]);
            }

            if (TempData["ErrorVenta"] != null)
            {
                model.Mensaje =
                    TempData["ErrorVenta"]?.ToString();
            }

            return View(model);
        }

        // GET: /Ventas/BuscarClientes?busqueda=...
        [HttpGet]
        public IActionResult BuscarClientes(string? busqueda)
        {
            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                const string sql = @"
                    SELECT
                        id_cliente AS ""IdCliente"",
                        nombre AS ""Nombre"",
                        apellido AS ""Apellido"",
                        identificacion AS ""Identificacion""
                    FROM public.cliente
                    WHERE estado = TRUE
                      AND es_mostrador = FALSE
                      AND (
                          NULLIF(BTRIM(@Busqueda), '') IS NULL
                          OR nombre ILIKE '%' || BTRIM(@Busqueda) || '%'
                          OR apellido ILIKE '%' || BTRIM(@Busqueda) || '%'
                          OR identificacion ILIKE '%' || BTRIM(@Busqueda) || '%'
                      )
                    ORDER BY nombre, apellido
                    LIMIT 25;";

                var clientes = connection.Query(
                    sql,
                    new
                    {
                        Busqueda =
                            busqueda?.Trim() ?? string.Empty
                    }
                )
                .Select(c => new
                {
                    idCliente = (int)c.IdCliente,
                    nombre = (string)c.Nombre,
                    apellido = (string)c.Apellido,
                    identificacion = (string?)c.Identificacion
                })
                .ToList();

                return Json(clientes);
            }
            catch (Exception)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        mensaje =
                            "No fue posible consultar los clientes."
                    }
                );
            }
        }

        // GET: /Ventas/BuscarProductos?busqueda=...
        [HttpGet]
        public IActionResult BuscarProductos(string? busqueda)
        {
            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                var fila = connection.QuerySingle(
                    @"CALL sp_buscar_productos_venta(
                        CAST(@p_busqueda AS VARCHAR),
                        NULL::JSON
                    )",
                    new
                    {
                        p_busqueda =
                            busqueda?.Trim() ?? string.Empty
                    },
                    commandType: CommandType.Text
                );

                string? json =
                    Convert.ToString(fila.o_productos);

                if (string.IsNullOrWhiteSpace(json))
                {
                    return Json(new List<ProductoVentaViewModel>());
                }

                var productos =
                    JsonSerializer.Deserialize<List<ProductoVentaViewModel>>(
                        json,
                        _jsonOptions
                    ) ?? new List<ProductoVentaViewModel>();

                return Json(productos);
            }
            catch (PostgresException ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        mensaje =
                            $"Error PostgreSQL al buscar productos: {ex.MessageText}"
                    }
                );
            }
            catch (Exception ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        mensaje =
                            $"Error al buscar productos: {ex.Message}"
                    }
                );
            }
        }

        // GET: /Ventas/ObtenerProducto?idProducto=1
        [HttpGet]
        public IActionResult ObtenerProducto(int idProducto)
        {
            if (idProducto <= 0)
            {
                return BadRequest(new
                {
                    mensaje =
                        "El identificador del producto no es válido."
                });
            }

            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                var fila = connection.QuerySingle(
                    @"CALL sp_obtener_producto_venta(
                        @p_id_producto,
                        NULL::JSON
                    )",
                    new
                    {
                        p_id_producto = idProducto
                    },
                    commandType: CommandType.Text
                );

                string? json =
                    Convert.ToString(fila.o_producto);

                if (string.IsNullOrWhiteSpace(json) ||
                    json == "null")
                {
                    return NotFound(new
                    {
                        mensaje =
                            "El producto no existe o está inactivo."
                    });
                }

                var producto =
                    JsonSerializer.Deserialize<ProductoVentaViewModel>(
                        json,
                        _jsonOptions
                    );

                if (producto == null)
                {
                    return NotFound(new
                    {
                        mensaje =
                            "No se encontró el producto."
                    });
                }

                return Json(producto);
            }
            catch (PostgresException ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        mensaje =
                            $"Error PostgreSQL al consultar el producto: {ex.MessageText}"
                    }
                );
            }
            catch (Exception ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        mensaje =
                            $"Error al consultar el producto: {ex.Message}"
                    }
                );
            }
        }

        // POST: /Ventas/Finalizar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Finalizar(
            CrearVentaViewModel model)
        {
            List<DetalleVentaViewModel> productos;

            if (!ModelState.IsValid)
            {
                TempData["ErrorVenta"] =
                    ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage)
                        .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
                    ?? "Verifique los datos de la venta.";

                return RedirectToAction(nameof(Crear));
            }

            try
            {
                productos =
                    JsonSerializer.Deserialize<List<DetalleVentaViewModel>>(
                        model.ProductosJson ?? "[]",
                        _jsonOptions
                    ) ?? new List<DetalleVentaViewModel>();
            }
            catch (JsonException)
            {
                TempData["ErrorVenta"] =
                    "Los productos enviados no tienen un formato válido.";

                return RedirectToAction(nameof(Crear));
            }

            if (productos.Count == 0)
            {
                TempData["ErrorVenta"] =
                    "Debe agregar al menos un producto a la venta.";

                return RedirectToAction(nameof(Crear));
            }

            if (productos.Any(p =>
                p.IdProducto <= 0 ||
                p.Cantidad <= 0 ||
                p.Cantidad != decimal.Round(p.Cantidad, 2)))
            {
                TempData["ErrorVenta"] =
                    "Verifique que los productos tengan una cantidad válida mayor que cero.";

                return RedirectToAction(nameof(Crear));
            }

            if (productos.GroupBy(p => p.IdProducto)
                         .Any(g => g.Count() > 1))
            {
                TempData["ErrorVenta"] =
                    "Hay productos repetidos en el carrito.";

                return RedirectToAction(nameof(Crear));
            }

            if (model.FormaPago != "CONTADO" &&
                model.FormaPago != "CREDITO")
            {
                TempData["ErrorVenta"] =
                    "Seleccione una forma de pago válida.";

                return RedirectToAction(nameof(Crear));
            }

            // =============================================
            // VALIDACION DE VENTA DE MOSTRADOR
            // =============================================

            if (model.VentaMostrador &&
                model.FormaPago != "CONTADO")
            {
                TempData["ErrorVenta"] =
                    "Las ventas de mostrador únicamente pueden realizarse de contado.";

                return RedirectToAction(nameof(Crear));
            }

            if (!model.VentaMostrador &&
                (!model.IdCliente.HasValue ||
                 model.IdCliente.Value <= 0))
            {
                TempData["ErrorVenta"] =
                    "Seleccione un cliente para la venta.";

                return RedirectToAction(nameof(Crear));
            }

            if (model.VentaMostrador &&
                model.IdCliente.HasValue)
            {
                TempData["ErrorVenta"] =
                    "No debe seleccionar un cliente en una venta de mostrador.";

                return RedirectToAction(nameof(Crear));
            }

            // =============================================
            // VALIDACION DE FECHA DE VENCIMIENTO
            // =============================================

            DateTime? fechaVencimiento =
                model.FechaVencimiento?.Date;

            if (model.FormaPago == "CREDITO")
            {
                if (!fechaVencimiento.HasValue)
                {
                    TempData["ErrorVenta"] =
                        "Debe indicar la fecha de vencimiento de la cuenta por cobrar.";

                    return RedirectToAction(nameof(Crear));
                }

                if (fechaVencimiento.Value < DateTime.Today)
                {
                    TempData["ErrorVenta"] =
                        "La fecha de vencimiento no puede ser anterior al día de hoy.";

                    return RedirectToAction(nameof(Crear));
                }
            }
            else if (fechaVencimiento.HasValue)
            {
                TempData["ErrorVenta"] =
                    "Las ventas de contado no deben incluir una fecha de vencimiento.";

                return RedirectToAction(nameof(Crear));
            }

            // =============================================
            // OBTENER Y VALIDAR CLIENTE
            // =============================================

            int idCliente;

            try
            {
                using var validacionCliente =
                    _dbConnection.CreateConnection();

                if (model.VentaMostrador)
                {
                    int? idMostrador =
                        validacionCliente.QuerySingleOrDefault<int?>(
                            @"
                            SELECT id_cliente
                            FROM public.cliente
                            WHERE es_mostrador = TRUE
                              AND estado = TRUE;
                            "
                        );

                    if (!idMostrador.HasValue ||
                        idMostrador.Value <= 0)
                    {
                        TempData["ErrorVenta"] =
                            "No se encontró el registro de venta de mostrador. Contacte al administrador.";

                        return RedirectToAction(nameof(Crear));
                    }

                    idCliente = idMostrador.Value;
                }
                else
                {
                    bool clienteValido =
                        validacionCliente.ExecuteScalar<bool>(
                            @"
                            SELECT EXISTS (
                                SELECT 1
                                FROM public.cliente
                                WHERE id_cliente = @IdCliente
                                  AND estado = TRUE
                                  AND es_mostrador = FALSE
                            );
                            ",
                            new
                            {
                                IdCliente = model.IdCliente.Value
                            }
                        );

                    if (!clienteValido)
                    {
                        TempData["ErrorVenta"] =
                            "El cliente seleccionado no existe, está inactivo o no es válido para esta modalidad.";

                        return RedirectToAction(nameof(Crear));
                    }

                    idCliente = model.IdCliente.Value;
                }
            }
            catch (Exception)
            {
                TempData["ErrorVenta"] =
                    "No fue posible validar el cliente de la venta.";

                return RedirectToAction(nameof(Crear));
            }

            if (model.DescuentoPorcentaje < 0 ||
                model.DescuentoPorcentaje > 100)
            {
                TempData["ErrorVenta"] =
                    "El descuento debe estar entre 0 y 100 %.";

                return RedirectToAction(nameof(Crear));
            }

            var claimId =
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier
                );

            if (!int.TryParse(claimId, out int idUsuario))
            {
                return Forbid();
            }

            // =============================================
            // REGISTRAR VENTA
            // =============================================

            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                var productosJson = JsonSerializer.Serialize(
                    productos.Select(p => new
                    {
                        IdProducto = p.IdProducto,
                        Cantidad = p.Cantidad
                    })
                );

                var parametros = new DynamicParameters();

                parametros.Add(
                    "p_cliente_id",
                    idCliente,
                    DbType.Int32
                );

                parametros.Add(
                    "p_forma_pago",
                    model.FormaPago,
                    DbType.String
                );

                parametros.Add(
                    "p_usuario_id",
                    idUsuario,
                    DbType.Int32
                );

                parametros.Add(
                    "p_descuento_porcentaje",
                    model.DescuentoPorcentaje,
                    DbType.Decimal
                );

                parametros.Add(
                    "p_productos",
                    productosJson,
                    DbType.String
                );

                parametros.Add(
                    "p_fecha_vencimiento",
                    fechaVencimiento,
                    DbType.Date
                );

                var fila = connection.QuerySingle(
                    @"CALL sp_registrar_venta_sprint3(
                        @p_cliente_id,
                        @p_forma_pago,
                        @p_usuario_id,
                        @p_descuento_porcentaje,
                        CAST(@p_productos AS JSON),
                        @p_fecha_vencimiento,
                        NULL::VARCHAR,
                        NULL::INTEGER
                    )",
                    parametros,
                    commandType: CommandType.Text
                );

                string estado =
                    Convert.ToString(fila.o_resultado)
                    ?? string.Empty;

                int? idVenta = fila.o_id_venta == null
                    ? null
                    : Convert.ToInt32(fila.o_id_venta);

                if (estado != "OK" || idVenta == null)
                {
                    TempData["ErrorVenta"] =
                        "No fue posible confirmar la venta.";

                    return RedirectToAction(nameof(Crear));
                }

                string codigoVenta =
                    connection.ExecuteScalar<string>(
                        @"
                        SELECT codigo_venta
                        FROM venta
                        WHERE id_venta = @IdVenta;
                        ",
                        new
                        {
                            IdVenta = idVenta.Value
                        }
                    ) ?? string.Empty;

                if (string.IsNullOrWhiteSpace(codigoVenta))
                {
                    throw new InvalidOperationException(
                        "La venta se registró, pero no fue posible obtener su código comercial."
                    );
                }

                // Mensaje correspondiente al tipo de venta.

                if (model.VentaMostrador)
                {
                    TempData["VentaExitosa"] =
                        $"La venta de mostrador #{codigoVenta} se registró correctamente.";
                }
                else if (model.FormaPago == "CREDITO")
                {
                    TempData["VentaExitosa"] =
                        $"La venta a crédito #{codigoVenta} se registró correctamente y se creó su cuenta por cobrar.";
                }
                else
                {
                    TempData["VentaExitosa"] =
                        $"La venta #{codigoVenta} se registró correctamente.";
                }

                TempData["IdVenta"] = idVenta.Value;

                // Las ventas de mostrador no tienen correo asociado.

                if (!model.VentaMostrador)
                {
                    try
                    {
                        await EnviarComprobanteVentaAsync(
                            connection,
                            idVenta.Value
                        );
                    }
                    catch (Exception)
                    {
                        TempData["AvisoCorreo"] =
                            "La venta se registró correctamente, pero no fue posible " +
                            "enviar el comprobante al correo del cliente.";
                    }
                }

                return RedirectToAction(nameof(Crear));
            }
            catch (PostgresException ex)
            {
                TempData["ErrorVenta"] =
                    ex.MessageText;

                return RedirectToAction(nameof(Crear));
            }
            catch (Exception)
            {
                TempData["ErrorVenta"] =
                    "Ocurrió un error al registrar la venta. " +
                    "Verifique la conexión y los procedimientos almacenados.";

                return RedirectToAction(nameof(Crear));
            }
        }

        // =====================================================
        // ENVIAR COMPROBANTE DE COMPRA POR CORREO
        // =====================================================

        private async Task EnviarComprobanteVentaAsync(
            IDbConnection connection,
            int idVenta)
        {
            var filaDetalle = connection.QuerySingle(
                @"CALL public.sp_obtener_detalle_venta_correo(
                    @p_id_venta,
                    NULL::TEXT
                )",
                new
                {
                    p_id_venta = idVenta
                },
                commandType: CommandType.Text
            );

            string? json =
                Convert.ToString(filaDetalle.o_detalle);

            if (string.IsNullOrWhiteSpace(json) ||
                json == "null")
            {
                throw new InvalidOperationException(
                    "No se encontró el detalle de la venta para generar el comprobante."
                );
            }

            using var documento =
                JsonDocument.Parse(json);

            JsonElement venta =
                documento.RootElement;

            string email =
                ObtenerTexto(venta, "Email");

            if (string.IsNullOrWhiteSpace(email))
            {
                throw new InvalidOperationException(
                    "El cliente no tiene un correo electrónico registrado."
                );
            }

            string codigoVenta =
                ObtenerTexto(venta, "CodigoVenta");

            string codigoComprobante =
                ObtenerTexto(
                    venta,
                    "CodigoComprobante");

            if (string.IsNullOrWhiteSpace(
                codigoComprobante))
            {
                throw new InvalidOperationException(
                    "No se encontro el codigo comercial del comprobante.");
            }

            if (string.IsNullOrWhiteSpace(codigoVenta))
            {
                throw new InvalidOperationException(
                    "No se encontró el código comercial de la venta."
                );
            }

            string nombreCliente = WebUtility.HtmlEncode(
                ObtenerTexto(venta, "NombreCliente")
            );

            string formaPago =
                ObtenerTexto(
                    venta,
                    "FormaPago"
                ).ToUpperInvariant();

            decimal subtotal =
                ObtenerDecimal(venta, "Subtotal");

            decimal descuento =
                ObtenerDecimal(venta, "Descuento");

            decimal impuesto =
                ObtenerDecimal(venta, "Impuesto");

            decimal total =
                ObtenerDecimal(venta, "TotalNeto");

            decimal saldoPendiente =
                ObtenerDecimal(venta, "SaldoPendiente");

            DateTime fecha =
                ObtenerFecha(venta, "Fecha");

            DateTime? fechaVencimiento =
                ObtenerFechaNullable(
                    venta,
                    "FechaVencimiento"
                );

            bool esCredito =
                formaPago == "CREDITO";

            string estadoPago = esCredito
                ? saldoPendiente <= 0
                    ? "Pagada"
                    : "Pendiente de pago"
                : "Pagada";

            var cultura =
                CultureInfo.GetCultureInfo("es-CR");

            string moneda(decimal valor) =>
                valor.ToString("C", cultura);

            var filasProductos =
                new StringBuilder();

            if (venta.TryGetProperty(
                    "Productos",
                    out JsonElement productos
                ) &&
                productos.ValueKind == JsonValueKind.Array)
            {
                foreach (
                    JsonElement producto
                    in productos.EnumerateArray()
                )
                {
                    string codigo = WebUtility.HtmlEncode(
                        ObtenerTexto(producto, "CodigoProducto")
                    );

                    string nombre = WebUtility.HtmlEncode(
                        ObtenerTexto(producto, "NombreProducto")
                    );

                    decimal cantidad =
                        ObtenerDecimal(producto, "Cantidad");

                    decimal precio =
                        ObtenerDecimal(producto, "PrecioUnitario");

                    decimal descuentoProducto =
                        ObtenerDecimal(producto, "Descuento");

                    decimal impuestoProducto =
                        ObtenerDecimal(producto, "Impuesto");

                    decimal subtotalProducto =
                        ObtenerDecimal(producto, "Subtotal");

                    filasProductos.Append($"""
                        <tr>
                            <td style="padding:12px 8px;border-bottom:1px solid #e5e7eb;">
                                <strong>{nombre}</strong><br>
                                <span style="color:#737373;font-size:12px;">{codigo}</span>
                            </td>
                            <td style="padding:12px 8px;text-align:center;border-bottom:1px solid #e5e7eb;">{cantidad:N2}</td>
                            <td style="padding:12px 8px;text-align:right;border-bottom:1px solid #e5e7eb;">{moneda(precio)}</td>
                            <td style="padding:12px 8px;text-align:right;border-bottom:1px solid #e5e7eb;">{moneda(descuentoProducto)}</td>
                            <td style="padding:12px 8px;text-align:right;border-bottom:1px solid #e5e7eb;">{moneda(impuestoProducto)}</td>
                            <td style="padding:12px 8px;text-align:right;border-bottom:1px solid #e5e7eb;"><strong>{moneda(subtotalProducto)}</strong></td>
                        </tr>
                        """);
                }
            }

            if (filasProductos.Length == 0)
            {
                throw new InvalidOperationException(
                    "La venta no contiene productos para generar el comprobante."
                );
            }

            string detallePago = esCredito
                ? $"""
                    <p style="margin:8px 0;">Estado de pago: <strong>{estadoPago}</strong></p>
                    <p style="margin:8px 0;">Saldo pendiente: <strong>{moneda(saldoPendiente)}</strong></p>
                    <p style="margin:8px 0;">Fecha de vencimiento: <strong>{(fechaVencimiento.HasValue ? fechaVencimiento.Value.ToString("dd/MM/yyyy") : "No indicada")}</strong></p>
                    """
                : """
                    <p style="margin:8px 0;">Estado de pago: <strong>Pagada en su totalidad</strong></p>
                    <p style="margin:8px 0;">Saldo pendiente: <strong>₡0,00</strong></p>
                    """;

            string tipoCompra = esCredito
                ? "Confirmación de compra a crédito"
                : "Comprobante de compra - Pagada";

            string cuerpoCorreo = $"""
                <!DOCTYPE html>
                <html lang="es">
                <head>
                    <meta charset="UTF-8">
                    <meta name="viewport" content="width=device-width, initial-scale=1.0">
                </head>
                <body style="margin:0;padding:24px;background:#f5f5f5;font-family:Arial,sans-serif;color:#262626;">
                    <div style="max-width:760px;margin:0 auto;background:#ffffff;border:1px solid #e5e7eb;border-radius:12px;overflow:hidden;">
                        <div style="padding:24px;background:#171717;color:#ffffff;">
                            <h1 style="margin:0;font-size:22px;">Charlie Shop</h1>
                            <p style="margin:8px 0 0;color:#d4d4d4;">{tipoCompra}</p>
                        </div>

                        <div style="padding:24px;">
                            <p>Hola <strong>{nombreCliente}</strong>,</p>

                            <p>Gracias por tu compra. A continuación encontrarás el comprobante con el detalle de tu pedido.</p>

                            <div style="padding:14px;background:#f5f5f5;border-radius:8px;margin:20px 0;">
                                <p style="margin:6px 0;">Comprobante: <strong>#{codigoComprobante}</strong></p>
                                <p style="margin:6px 0;">N&uacute;mero de venta: <strong>#{codigoVenta}</strong></p>
                                <p style="margin:6px 0;">Fecha: <strong>{fecha:dd/MM/yyyy HH:mm}</strong></p>
                                <p style="margin:6px 0;">Forma de pago: <strong>{(esCredito ? "Crédito" : "Contado")}</strong></p>
                            </div>

                            <h3 style="margin:24px 0 10px;">Detalle de productos</h3>

                            <div style="overflow-x:auto;">
                                <table style="width:100%;border-collapse:collapse;font-size:13px;">
                                    <thead>
                                        <tr style="background:#f5f5f5;text-align:left;">
                                            <th style="padding:10px 8px;">Producto</th>
                                            <th style="padding:10px 8px;text-align:center;">Cant.</th>
                                            <th style="padding:10px 8px;text-align:right;">Precio</th>
                                            <th style="padding:10px 8px;text-align:right;">Desc.</th>
                                            <th style="padding:10px 8px;text-align:right;">Impuesto</th>
                                            <th style="padding:10px 8px;text-align:right;">Subtotal</th>
                                        </tr>
                                    </thead>

                                    <tbody>{filasProductos}</tbody>
                                </table>
                            </div>

                            <div style="max-width:340px;margin:20px 0 20px auto;padding:16px;background:#fafafa;border-radius:8px;">
                                <p style="margin:7px 0;">Subtotal: <strong>{moneda(subtotal)}</strong></p>
                                <p style="margin:7px 0;">Descuento: <strong>{moneda(descuento)}</strong></p>
                                <p style="margin:7px 0;">Impuestos: <strong>{moneda(impuesto)}</strong></p>
                                <p style="margin:12px 0 0;padding-top:12px;border-top:1px solid #e5e7eb;font-size:17px;">Total: <strong>{moneda(total)}</strong></p>
                            </div>

                            <div style="padding:16px;background:{(esCredito ? "#fff7ed" : "#f0fdf4")};border-radius:8px;">
                                <h3 style="margin:0 0 10px;">Información de pago</h3>
                                {detallePago}
                            </div>

                            <p style="margin-top:26px;">Gracias por confiar en Charlie Shop.</p>

                            <p>Saludos,<br><strong>Charlie Shop</strong></p>
                        </div>

                        <div style="padding:14px 24px;background:#fafafa;border-top:1px solid #e5e7eb;color:#737373;font-size:12px;">
                            Este correo es un comprobante informativo de compra y no sustituye una factura electrónica tributaria.
                        </div>
                    </div>
                </body>
                </html>
                """;

            string asunto = esCredito
                ? $"Charlie Shop - Compra a crédito #{codigoComprobante}"
                : $"Charlie Shop - Comprobante de compra #{codigoComprobante}";

            await _emailService.SendAsync(
                email,
                asunto,
                cuerpoCorreo
            );
        }

        private static string ObtenerTexto(
            JsonElement elemento,
            string propiedad)
        {
            if (!elemento.TryGetProperty(
                    propiedad,
                    out JsonElement valor
                ) ||
                valor.ValueKind == JsonValueKind.Null)
            {
                return string.Empty;
            }

            return valor.ValueKind == JsonValueKind.String
                ? valor.GetString() ?? string.Empty
                : valor.ToString();
        }

        private static int ObtenerEntero(
            JsonElement elemento,
            string propiedad)
        {
            return elemento.TryGetProperty(
                       propiedad,
                       out JsonElement valor
                   ) &&
                   valor.TryGetInt32(out int resultado)
                ? resultado
                : 0;
        }

        private static decimal ObtenerDecimal(
            JsonElement elemento,
            string propiedad)
        {
            if (!elemento.TryGetProperty(
                    propiedad,
                    out JsonElement valor
                ) ||
                valor.ValueKind == JsonValueKind.Null)
            {
                return 0m;
            }

            if (valor.ValueKind == JsonValueKind.Number &&
                valor.TryGetDecimal(out decimal numero))
            {
                return numero;
            }

            return decimal.TryParse(
                valor.ToString(),
                NumberStyles.Any,
                CultureInfo.InvariantCulture,
                out decimal resultado
            ) ? resultado : 0m;
        }

        private static DateTime ObtenerFecha(
            JsonElement elemento,
            string propiedad)
        {
            return ObtenerFechaNullable(
                elemento,
                propiedad
            ) ?? DateTime.MinValue;
        }

        private static DateTime? ObtenerFechaNullable(
            JsonElement elemento,
            string propiedad)
        {
            if (!elemento.TryGetProperty(
                    propiedad,
                    out JsonElement valor
                ) ||
                valor.ValueKind == JsonValueKind.Null ||
                string.IsNullOrWhiteSpace(valor.ToString()))
            {
                return null;
            }

            return DateTime.TryParse(
                valor.ToString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal,
                out DateTime fecha
            ) ? fecha : null;
        }
    }
}