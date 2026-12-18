using System.Globalization;
using System.Collections.Concurrent;
using System.Threading;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CharlieShop.Data;
using CharlieShop.Models;
using CharlieShop.Services.Tools;
using Microsoft.Extensions.Logging;
using CharlieShop.Services.Chatbot_Analytics;

namespace CharlieShop.Services
{
    public class AsistenteConversationService
    {
        // Serializa los mensajes de una misma conversación incluso si el servicio
        // está registrado como Scoped/Transient y existen varias instancias.
        // Se conserva la entrada por conversación para evitar carreras al liberar
        // y recrear semáforos mientras otra solicitud espera.
        private static readonly ConcurrentDictionary<int, SemaphoreSlim>
            BloqueosPorConversacion = new();

        private const int LongitudMaximaMensaje = 5000;
        private readonly AsistenteRepository _repository;
        private readonly AsistenteService _asistenteService;
        private readonly DatabaseSchemaService _databaseSchemaService;
        private readonly DynamicQueryService _dynamicQueryService;

        private readonly ProductoTools _productoTools;
        private readonly InventarioTools _inventarioTools;
        private readonly MovimientoInventarioTools _movimientoInventarioTools;
        private readonly VentaTools _ventaTools;
        private readonly ClienteTools _clienteTools;
        private readonly CuentaPorCobrarTools _cuentaPorCobrarTools;
        private readonly PagoTools _pagoTools;
        private readonly NotificacionTools _notificacionTools;
        private readonly UsuarioTools _usuarioTools;
        private readonly RespaldoTools _respaldoTools;
        private readonly ReportesTools _reportesTools;

        private readonly AnaliticaIntentService _analiticaIntentService;
        private readonly AnaliticaTools _analiticaTools;
        private readonly AnaliticaResponseService _analiticaResponseService;

        private readonly ILogger<AsistenteConversationService> _logger;

        private sealed record ClienteResolucionResultado(
            string Estado,
            string Criterio,
            List<string> Coincidencias
        );

        private static readonly HashSet<string> AccionesPermitidas =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "producto_buscar", "producto_detalle", "productos_inactivos",
                "inventario_buscar", "inventario_bajo", "inventario_agotado",
                "movimientos_buscar", "movimientos_recientes",
                "movimiento_detalle", "movimientos_producto", "movimientos_resumen",
                "ventas_buscar", "venta_detalle", "ventas_recientes", "ventas_colaborador", "ventas_resumen", "ventas_por_colaborador",
                "clientes_buscar", "clientes_resumen", "cliente_detalle", "cliente_compras", "cliente_resumen",
                "cuentas_buscar", "cuentas_vencidas", "cuenta_detalle", "cuentas_resumen",
                "pagos_buscar", "pago_detalle", "pagos_cuenta", "pagos_cliente", "pagos_resumen",
                "notificaciones_buscar", "notificacion_detalle",
                "notificaciones_no_leidas", "notificaciones_producto", "notificaciones_resumen",
                "usuarios_buscar", "usuario_detalle", "usuario_buscar_nombre",
                "roles_buscar", "rol_detalle", "usuarios_rol", "usuarios_resumen",
                "respaldos_buscar", "respaldo_detalle", "respaldos_recientes", "respaldos_resumen",
                "reporte_ventas", "reporte_clientes", "reporte_cuentas",
                "reporte_inventario", "reporte_productos_vendidos",
                "consulta_dinamica", "aclarar", "general"
            };

        private static readonly HashSet<string> PropiedadesPermitidas =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "accion", "criterio", "idVenta", "idCliente", "idCuenta",
                "idProducto", "idPago", "idNotificacion", "idUsuario", "idRol",
                "idRespaldo", "idMovimiento", "cantidad", "fechaInicio",
                "fechaFin", "estado", "tipo", "leida", "activa", "pregunta"
            };

        public AsistenteConversationService(
            AsistenteRepository repository,
            AsistenteService asistenteService,
            ProductoTools productoTools,
            InventarioTools inventarioTools,
            MovimientoInventarioTools movimientoInventarioTools,
            VentaTools ventaTools,
            ClienteTools clienteTools,
            CuentaPorCobrarTools cuentaPorCobrarTools,
            PagoTools pagoTools,
            NotificacionTools notificacionTools,
            UsuarioTools usuarioTools,
            RespaldoTools respaldoTools,
            ReportesTools reportesTools,
            DatabaseSchemaService databaseSchemaService,
            DynamicQueryService dynamicQueryService,
            AnaliticaIntentService analiticaIntentService,
            AnaliticaTools analiticaTools,
            AnaliticaResponseService analiticaResponseService,
            ILogger<AsistenteConversationService> logger)
        {
            _repository = repository;
            _asistenteService = asistenteService;
            _databaseSchemaService = databaseSchemaService;
            _dynamicQueryService = dynamicQueryService;
            _productoTools = productoTools;
            _inventarioTools = inventarioTools;
            _movimientoInventarioTools = movimientoInventarioTools;
            _ventaTools = ventaTools;
            _clienteTools = clienteTools;
            _cuentaPorCobrarTools = cuentaPorCobrarTools;
            _pagoTools = pagoTools;
            _notificacionTools = notificacionTools;
            _usuarioTools = usuarioTools;
            _respaldoTools = respaldoTools;
            _reportesTools = reportesTools;

            _analiticaIntentService = analiticaIntentService;
            _analiticaTools = analiticaTools;
            _analiticaResponseService = analiticaResponseService;

            _logger = logger;
        }

        public async Task<int> CrearConversacionAsync(int usuarioId)
        {
            return await _repository.CrearConversacionAsync(
                usuarioId,
                "Charlie"
            );
        }

        public async Task<AsistenteResponse> EnviarMensajeAsync(
            int conversacionId,
            int usuarioId,
            string mensaje)
        {
            if (conversacionId <= 0 || usuarioId <= 0)
            {
                return new AsistenteResponse
                {
                    Exito = false,
                    Error = "La conversación o el usuario indicado no es válido."
                };
            }

            if (string.IsNullOrWhiteSpace(mensaje))
            {
                return new AsistenteResponse
                {
                    Exito = false,
                    Error = "El mensaje no puede estar vacío."
                };
            }

            mensaje = mensaje.Trim();

            if (mensaje.Length > LongitudMaximaMensaje)
            {
                return new AsistenteResponse
                {
                    Exito = false,
                    Error = $"El mensaje supera el límite de {LongitudMaximaMensaje} caracteres."
                };
            }

            SemaphoreSlim bloqueo = BloqueosPorConversacion.GetOrAdd(
                conversacionId,
                static _ => new SemaphoreSlim(1, 1)
            );

            await bloqueo.WaitAsync();

            try
            {
                return await EnviarMensajeInternoAsync(
                    conversacionId,
                    usuarioId,
                    mensaje
                );
            }
            finally
            {
                bloqueo.Release();
            }
        }

        private async Task<AsistenteResponse> EnviarMensajeInternoAsync(
            int conversacionId,
            int usuarioId,
            string mensaje)
        {
            bool pertenece = await _repository
                .ConversacionPerteneceAUsuarioAsync(
                    conversacionId,
                    usuarioId
                );

            if (!pertenece)
            {
                return new AsistenteResponse
                {
                    Exito = false,
                    Error = "No tienes acceso a esta conversación."
                };
            }

            var mensajeUsuario = new Mensaje
            {
                ConversacionId = conversacionId,
                Rol = "user",
                Contenido = mensaje,
                EstadoLectura = true,
                EstadoProcesamiento = "pendiente"
            };

            int mensajeId = await _repository.GuardarMensajeAsync(
                mensajeUsuario
            );

            try
            {
                await _repository.ActualizarEstadoMensajeAsync(
                    mensajeId,
                    "procesando"
                );

                var historial = (
                    await _repository.ObtenerHistorialAsync(
                        conversacionId,
                        usuarioId
                    )
                ).ToList();

                // Bloqueo de seguridad previo a cualquier interpretación del modelo,
                // herramienta especializada o consulta SQL dinámica.
                if (EsSolicitudDeCredenciales(mensaje))
                {
                    const string respuestaSeguridad =
                        "No puedo mostrar, consultar ni revelar contraseñas, hashes, tokens, claves o credenciales de los usuarios. " +
                        "Esa información está protegida y no está disponible para consultas del asistente.";

                    _logger.LogWarning(
                        "Se bloqueó una solicitud de información de autenticación. Conversación: {ConversacionId}; Mensaje: {MensajeId}",
                        conversacionId,
                        mensajeId);

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaSeguridad);
                }

                // Conteo determinista de ventas por estado.
                // Evita que preguntas por EN_PROCESO reciban el resumen general
                // de ventas FINALIZADAS.
                if (IntentarDetectarConteoVentasPorEstado(
                    mensaje,
                    historial,
                    out string estadoConteo,
                    out DateTime? fechaInicioConteo,
                    out DateTime? fechaFinConteo,
                    out string? periodoConteo))
                {
                    int cantidadVentas = await _ventaTools.ContarVentasPorEstadoAsync(
                        estadoConteo,
                        fechaInicioConteo,
                        fechaFinConteo);

                    string estadoLegible = estadoConteo switch
                    {
                        "EN_PROCESO" => "en proceso",
                        "FINALIZADA" => "finalizadas",
                        "CANCELADA" => "canceladas",
                        _ => estadoConteo.Replace('_', ' ').ToLowerInvariant()
                    };

                    string alcance = string.IsNullOrWhiteSpace(periodoConteo)
                        ? "en todo el historial"
                        : $"en {periodoConteo.ToLowerInvariant()}";

                    string respuestaConteo = cantidadVentas == 0
                        ? $"No se registran ventas {estadoLegible} {alcance}."
                        : $"Se registran {cantidadVentas} {(cantidadVentas == 1 ? "venta" : "ventas")} {estadoLegible} {alcance}.";

                    _logger.LogInformation(
                        "CONTEO DE VENTAS POR ESTADO RESUELTO DIRECTAMENTE. Estado: {Estado}; Cantidad: {Cantidad}; Periodo: {Periodo}",
                        estadoConteo,
                        cantidadVentas,
                        periodoConteo ?? "Historial completo");

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaConteo);
                }

                // Consulta determinista: clientes que tienen cuentas por cobrar con saldo.
                // También cubre seguimientos como "¿qué clientes están ligados a estas cuentas?"
                // y evita buscar literalmente "saldo pendiente" dentro del nombre del cliente.
                if (EsConsultaClientesConSaldoPendiente(mensaje))
                {
                    var clientesConSaldo = (await _cuentaPorCobrarTools
                        .ConsultarClientesConSaldoPendienteAsync()).ToList();

                    string respuestaCuentasClientes;

                    if (clientesConSaldo.Count == 0)
                    {
                        respuestaCuentasClientes =
                            "Actualmente no hay clientes con cuentas por cobrar que tengan saldo pendiente.";
                    }
                    else
                    {
                        var cultura = CultureInfo.GetCultureInfo("es-CR");
                        decimal saldoTotal = clientesConSaldo.Sum(x => x.SaldoPendiente);
                        int totalCuentas = clientesConSaldo.Sum(x => x.CantidadCuentasPendientes);

                        string detalleClientes = string.Join("\n", clientesConSaldo.Select(x =>
                            $"- {x.NombreCompleto}: {x.CantidadCuentasPendientes} " +
                            $"{(x.CantidadCuentasPendientes == 1 ? "cuenta" : "cuentas")}, " +
                            $"saldo {x.SaldoPendiente.ToString("C2", cultura)}" +
                            (string.IsNullOrWhiteSpace(x.NumerosCuentas)
                                ? string.Empty
                                : $" (cuenta(s): {x.NumerosCuentas})")));

                        respuestaCuentasClientes =
                            $"Actualmente hay {clientesConSaldo.Count} " +
                            $"{(clientesConSaldo.Count == 1 ? "cliente" : "clientes")} " +
                            $"con {totalCuentas} {(totalCuentas == 1 ? "cuenta pendiente" : "cuentas pendientes")}. " +
                            $"El saldo pendiente total es {saldoTotal.ToString("C2", cultura)}.\n\n" +
                            detalleClientes;
                    }

                    _logger.LogInformation(
                        "CONSULTA DE CLIENTES CON SALDO PENDIENTE RESUELTA DIRECTAMENTE. Clientes: {Cantidad}",
                        clientesConSaldo.Count);

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaCuentasClientes);
                }

                // Consultas de precio de un producto concreto: pertenecen al catálogo,
                // no al módulo de inventario. Se resuelven directamente con ProductoTools.
                if (IntentarExtraerCriterioPrecioProducto(mensaje, out string criterioPrecio))
                {
                    var productosPrecio = (await _productoTools.BuscarProductosAsync(criterioPrecio)).ToList();

                    string criterioNormalizado = NormalizarTexto(criterioPrecio);
                    var productoExacto = productosPrecio.FirstOrDefault(p =>
                        string.Equals(NormalizarTexto(p.Nombre ?? string.Empty), criterioNormalizado, StringComparison.Ordinal) ||
                        string.Equals(NormalizarTexto(p.Codigo ?? string.Empty), criterioNormalizado, StringComparison.Ordinal));

                    if (productoExacto != null)
                    {
                        string precio = Convert.ToDecimal(productoExacto.PrecioVenta, CultureInfo.InvariantCulture)
                            .ToString("C2", CultureInfo.GetCultureInfo("es-CR"));

                        string respuestaPrecio = $"{productoExacto.Nombre} ({productoExacto.Codigo}) tiene un precio de venta de {precio}.";

                        _logger.LogInformation(
                            "CONSULTA DE PRECIO RESUELTA DIRECTAMENTE. Criterio: {Criterio}; Producto: {Codigo}",
                            criterioPrecio,
                            productoExacto.Codigo);

                        return await GuardarRespuestaAsync(conversacionId, mensajeId, respuestaPrecio);
                    }

                    if (productosPrecio.Count == 1)
                    {
                        var producto = productosPrecio[0];
                        string precio = Convert.ToDecimal(producto.PrecioVenta, CultureInfo.InvariantCulture)
                            .ToString("C2", CultureInfo.GetCultureInfo("es-CR"));

                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            $"{producto.Nombre} ({producto.Codigo}) tiene un precio de venta de {precio}.");
                    }

                    if (productosPrecio.Count > 1)
                    {
                        string opcionesPrecio = string.Join("\n", productosPrecio.Take(8).Select(p =>
                            $"- {p.Nombre} ({p.Codigo})"));

                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            "Encontré varios productos que coinciden. ¿Cuál deseas consultar?\n" + opcionesPrecio);
                    }

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        $"No encontré un producto activo que coincida con \"{criterioPrecio}\". Verifica el nombre o código e inténtalo nuevamente.");
                }

                // Consultas de existencias de un producto concreto: se resuelven
                // directamente con el texto del usuario, sin depender del modelo.
                if (IntentarExtraerCriterioProductoInventario(mensaje, out string criterioInventario))
                {
                    var coincidenciasInventario = (await _inventarioTools
                        .ConsultarExistenciasAsync(criterioInventario)).ToList();

                    if (coincidenciasInventario.Count == 0)
                    {
                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            $"No encontré un producto activo que coincida con \"{criterioInventario}\". Verifica el nombre o código e inténtalo nuevamente."
                        );
                    }

                    var coincidenciasJson = coincidenciasInventario
                        .Select(x => JsonSerializer.SerializeToElement(x)).ToList();

                    var coincidenciaExacta = coincidenciasJson.FirstOrDefault(x =>
                        string.Equals(
                            NormalizarTexto(ObtenerPropiedadTexto(x, "Nombre") ?? string.Empty),
                            NormalizarTexto(criterioInventario),
                            StringComparison.Ordinal));

                    if (coincidenciasInventario.Count > 1 && coincidenciaExacta.ValueKind != JsonValueKind.Object)
                    {
                        string opciones = string.Join("\n", coincidenciasJson.Take(8).Select(x =>
                        {
                            string nombre = ObtenerPropiedadTexto(x, "Nombre") ?? "Producto sin nombre";
                            string codigo = ObtenerPropiedadTexto(x, "Codigo") ?? "Sin código";
                            string stock = ObtenerPropiedadTexto(x, "StockActual") ?? "0";
                            return $"- {nombre} ({codigo}): {stock} unidades";
                        }));

                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            "Encontré varios productos que coinciden. ¿Cuál deseas consultar?\n" + opciones
                        );
                    }

                    JsonElement productoInventario = coincidenciaExacta.ValueKind == JsonValueKind.Object
                        ? coincidenciaExacta
                        : coincidenciasJson[0];

                    string nombreProducto = ObtenerPropiedadTexto(productoInventario, "Nombre") ?? "Producto";
                    string codigoProducto = ObtenerPropiedadTexto(productoInventario, "Codigo") ?? "Sin código";
                    string stockActual = FormatearCantidadInventario(ObtenerPropiedadTexto(productoInventario, "StockActual"));
                    string stockMinimo = FormatearCantidadInventario(ObtenerPropiedadTexto(productoInventario, "StockMinimo"));
                    string estadoStock = ObtenerEstadoStock(stockActual, stockMinimo);
                    string ubicacion = ObtenerPropiedadTexto(productoInventario, "Ubicacion") ?? string.Empty;

                    string respuestaInventario = $"{nombreProducto} ({codigoProducto}) tiene {stockActual} unidades en existencia. " +
                        $"Stock mínimo configurado: {stockMinimo}. Estado: {estadoStock}." +
                        (string.IsNullOrWhiteSpace(ubicacion) ? string.Empty : $" Ubicación: {ubicacion}.");

                    _logger.LogInformation(
                        "CONSULTA DE EXISTENCIAS POR PRODUCTO RESUELTA DIRECTAMENTE. Criterio: {Criterio}; Coincidencias: {Cantidad}",
                        criterioInventario,
                        coincidenciasInventario.Count);

                    return await GuardarRespuestaAsync(conversacionId, mensajeId, respuestaInventario);
                }

                // Consultas inequívocas de precio y existencias: se ejecutan directamente
                // contra PostgreSQL para no depender de que el modelo interprete el esquema.
                if (IntentarDetectarConsultaProductoInventario(mensaje, out string tipoConsultaProductoInventario))
                {
                    object datosConsulta;
                    string respuestaDirecta;

                    switch (tipoConsultaProductoInventario)
                    {
                        case "producto_mas_caro":
                            {
                                var producto = await _productoTools.ObtenerProductoMasCaroAsync();
                                datosConsulta = producto == null ? new { Encontrado = false } : new
                                {
                                    Encontrado = true,
                                    producto.Nombre,
                                    producto.Codigo,
                                    producto.PrecioVenta,
                                    Moneda = "CRC"
                                };
                                respuestaDirecta = producto == null
                                    ? "No hay productos activos con precio registrado."
                                    : $"El producto activo más caro es {producto.Nombre}, con un precio de ₡{Convert.ToDecimal(producto.PrecioVenta, CultureInfo.GetCultureInfo("es-CR")).ToString("N2", CultureInfo.GetCultureInfo("es-CR"))}.";
                                break;
                            }
                        case "producto_mas_barato":
                            {
                                var producto = await _productoTools.ObtenerProductoMasBaratoAsync();
                                datosConsulta = producto == null ? new { Encontrado = false } : new
                                {
                                    Encontrado = true,
                                    producto.Nombre,
                                    producto.Codigo,
                                    producto.PrecioVenta,
                                    Moneda = "CRC"
                                };
                                respuestaDirecta = producto == null
                                    ? "No hay productos activos con precio registrado."
                                    : $"El producto activo más barato es {producto.Nombre}, con un precio de ₡{Convert.ToDecimal(producto.PrecioVenta, CultureInfo.GetCultureInfo("es-CR")).ToString("N2", CultureInfo.GetCultureInfo("es-CR"))}.";
                                break;
                            }
                        case "stock_bajo":
                            {
                                var resultados = (await _inventarioTools.ConsultarStockBajoAsync()).ToList();
                                datosConsulta = new { Tipo = "Productos con stock bajo", Cantidad = resultados.Count, Resultados = resultados };
                                respuestaDirecta = resultados.Count == 0
                                    ? "No hay productos activos con stock bajo según sus niveles mínimos configurados."
                                    : $"Hay {resultados.Count} productos activos con stock bajo.";
                                break;
                            }
                        case "agotados":
                            {
                                var resultados = (await _inventarioTools.ConsultarAgotadosAsync()).ToList();
                                datosConsulta = new { Tipo = "Productos agotados", Cantidad = resultados.Count, Resultados = resultados };
                                respuestaDirecta = resultados.Count == 0
                                    ? "No hay productos activos agotados."
                                    : $"Hay {resultados.Count} productos activos agotados.";
                                break;
                            }
                        case "disponibles":
                            {
                                var resultados = (await _inventarioTools.ConsultarDisponiblesAsync()).ToList();
                                datosConsulta = new { Tipo = "Productos disponibles", Cantidad = resultados.Count, Resultados = resultados };
                                respuestaDirecta = resultados.Count == 0
                                    ? "No hay productos activos disponibles con las reglas actuales de stock."
                                    : $"Hay {resultados.Count} productos activos disponibles.";
                                break;
                            }
                        default:
                            {
                                datosConsulta = await _inventarioTools.ObtenerResumenExistenciasAsync();
                                respuestaDirecta = "Este es el resumen actual de existencias de los productos activos.";
                                break;
                            }
                    }

                    _logger.LogInformation(
                        "CONSULTA PRODUCTO/INVENTARIO RESUELTA DIRECTAMENTE: {Tipo}",
                        tipoConsultaProductoInventario
                    );

                    string contextoProductoInventario = JsonSerializer.Serialize(
                        new
                        {
                            Herramienta = "consulta_producto_inventario",
                            Operacion = tipoConsultaProductoInventario,
                            Definiciones = new
                            {
                                StockAgotado = "stock_actual <= 0",
                                StockBajo = "stock_minimo > 0 y 0 < stock_actual <= stock_minimo",
                                Disponible = "stock_actual > 0 y (stock_minimo = 0 o stock_actual > stock_minimo)",
                                Precio = "precio_venta en colones costarricenses"
                            },
                            Datos = datosConsulta
                        },
                        new JsonSerializerOptions { WriteIndented = true }
                    );

                    var respuestaIAProductoInventario = await _asistenteService.EnviarMensajeAsync(
                        historial,
                        contextoProductoInventario
                    );

                    if (!respuestaIAProductoInventario.Exito ||
                        string.IsNullOrWhiteSpace(respuestaIAProductoInventario.Respuesta))
                    {
                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            respuestaDirecta
                        );
                    }

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaIAProductoInventario.Respuesta
                    );
                }

                // ======================================================
                // MOTOR DE ANALÍTICA: CONSULTAS PREPARADAS
                // ======================================================
                // Se ejecuta después de las consultas directas de producto/inventario
                // ya existentes y antes de delegar preguntas analíticas al modelo.
                var intencionAnalitica = _analiticaIntentService.Detectar(mensaje);

                if (intencionAnalitica != null)
                {
                    _logger.LogInformation(
                        "CONSULTA ANALÍTICA DETECTADA: {Consulta}; Período: {Periodo}",
                        intencionAnalitica.Consulta,
                        intencionAnalitica.Periodo
                    );

                    var resultadosAnaliticos = await _analiticaTools.EjecutarAsync(
                        intencionAnalitica.Consulta,
                        intencionAnalitica.FechaInicio,
                        intencionAnalitica.FechaFin,
                        intencionAnalitica.Limite
                    );

                    string respuestaAnalitica = _analiticaResponseService.Formatear(
                        intencionAnalitica,
                        resultadosAnaliticos
                    );

                    _logger.LogInformation(
                        "CONSULTA ANALÍTICA COMPLETADA: {Consulta}; Filas: {Cantidad}",
                        intencionAnalitica.Consulta,
                        resultadosAnaliticos.Count
                    );

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaAnalitica
                    );
                }

                // Conteos de clientes: se resuelven directamente en PostgreSQL.
                // Así no dependemos de que el modelo seleccione correctamente activa=true/false.
                if (IntentarDetectarConsultaAgregadaClientes(mensaje, out string tipoConsultaCliente))
                {
                    bool? estadoCliente = tipoConsultaCliente switch
                    {
                        "cantidad_activos" => true,
                        "cantidad_inactivos" => false,
                        _ => null
                    };

                    int cantidadClientes = await _clienteTools.ContarClientesAsync(estadoCliente);

                    string respuestaCliente = tipoConsultaCliente switch
                    {
                        "cantidad_activos" => $"Hay {cantidadClientes} clientes activos en la base de datos.",
                        "cantidad_inactivos" => $"Hay {cantidadClientes} clientes inactivos en la base de datos.",
                        _ => $"Hay {cantidadClientes} clientes registrados en la base de datos."
                    };


                    _logger.LogInformation(
                        "CONSULTA AGREGADA DE CLIENTES RESUELTA EN POSTGRESQL: {Tipo}",
                        tipoConsultaCliente
                    );

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaCliente
                    );
                }

                // Consultas agregadas simples de productos: se resuelven directamente
                // en PostgreSQL para evitar errores de clasificación o cálculos del modelo.
                if (IntentarDetectarConsultaAgregadaProductos(mensaje, out string tipoConsulta))
                {
                    string respuestaProducto;

                    if (tipoConsulta == "promedio_activos" ||
                        tipoConsulta == "promedio_todos")
                    {
                        bool soloActivos = tipoConsulta == "promedio_activos";
                        decimal? promedio = await _productoTools.ObtenerPrecioPromedioAsync(
                            soloActivos ? true : null
                        );

                        respuestaProducto = promedio.HasValue
                            ? $"El precio promedio {(soloActivos ? "de los productos activos" : "de todos los productos")} es ₡{promedio.Value.ToString("N2", CultureInfo.GetCultureInfo("es-CR"))}."
                            : soloActivos
                                ? "No hay productos activos con un precio disponible para calcular el promedio."
                                : "No hay productos con un precio disponible para calcular el promedio.";
                    }
                    else
                    {
                        bool? estadoProducto = tipoConsulta switch
                        {
                            "cantidad_activos" => true,
                            "cantidad_inactivos" => false,
                            _ => null
                        };

                        int cantidadProductos = await _productoTools.ContarProductosAsync(estadoProducto);

                        respuestaProducto = tipoConsulta switch
                        {
                            "cantidad_activos" => $"Hay {cantidadProductos} productos activos en la base de datos.",
                            "cantidad_inactivos" => $"Hay {cantidadProductos} productos inactivos en la base de datos.",
                            _ => $"Hay {cantidadProductos} productos en total en la base de datos."
                        };
                    }

                    _logger.LogInformation(
                        "CONSULTA AGREGADA DE PRODUCTOS RESUELTA EN POSTGRESQL: {Tipo}",
                        tipoConsulta
                    );

                    // La consulta ya produjo un resultado determinista: no se realiza
                    // una segunda llamada al modelo para reformular un número exacto.
                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaProducto
                    );
                }

                string instrucciones = """
                    Eres Charlie, el asistente virtual de Charlie Shop.

                    Tu función es ayudar a consultar información comercial
                    y administrativa del sistema.

                    Analiza el último mensaje del usuario considerando
                    todo el historial de la conversación.

                    IMPORTANTE:
                    Debes seleccionar obligatoriamente UNA de las acciones
                    permitidas que aparecen en esta instrucción.

                    PROHIBIDO:
                    - Inventar nombres de acciones.
                    - Utilizar "consulta", "buscar", "consultar",
                      "informacion" o "database" como acciones.
                    - Devolver nombres de acciones que no estén
                      en la lista permitida.
                    - Devolver explicaciones fuera del JSON.

                    Devuelve exclusivamente un objeto JSON válido.

                    FORMATO:
                    {
                        "accion": "inventario_bajo",
                        "criterio": null,
                        "idVenta": null,
                        "idCliente": null,
                        "idCuenta": null,
                        "idProducto": null,
                        "idPago": null,
                        "idNotificacion": null,
                        "idUsuario": null,
                        "idRol": null,
                        "idRespaldo": null,
                        "idMovimiento": null,
                        "cantidad": 10,
                        "fechaInicio": null,
                        "fechaFin": null,
                        "estado": null,
                        "tipo": null,
                        "leida": null,
                        "activa": null,
                        "pregunta": null
                    }

                    ACCIONES PERMITIDAS:

                    PRODUCTOS:
                    - producto_buscar
                    - producto_detalle
                    - productos_inactivos

                    INVENTARIO:
                    - inventario_buscar
                    - inventario_bajo
                    - inventario_agotado
                    - movimientos_buscar
                    - movimientos_recientes
                    - movimiento_detalle
                    - movimientos_producto
                    - movimientos_resumen

                    VENTAS:
                    - ventas_buscar
                    - venta_detalle
                    - ventas_recientes
                    - ventas_colaborador
                    - ventas_resumen
                    - ventas_por_colaborador

                    CLIENTES:
                    - clientes_buscar
                    - clientes_resumen
                    - cliente_detalle
                    - cliente_compras
                    - cliente_resumen

                    CUENTAS POR COBRAR:
                    - cuentas_buscar
                    - cuentas_vencidas
                    - cuenta_detalle
                    - cuentas_resumen

                    PAGOS:
                    - pagos_buscar
                    - pago_detalle
                    - pagos_cuenta
                    - pagos_cliente
                    - pagos_resumen

                    NOTIFICACIONES:
                    - notificaciones_buscar
                    - notificacion_detalle
                    - notificaciones_no_leidas
                    - notificaciones_producto
                    - notificaciones_resumen

                    USUARIOS Y ROLES:
                    - usuarios_buscar
                    - usuario_detalle
                    - usuario_buscar_nombre
                    - roles_buscar
                    - rol_detalle
                    - usuarios_rol
                    - usuarios_resumen

                    RESPALDOS:
                    - respaldos_buscar
                    - respaldo_detalle
                    - respaldos_recientes
                    - respaldos_resumen

                    REPORTES:
                    - reporte_ventas
                    - reporte_clientes
                    - reporte_cuentas
                    - reporte_inventario
                    - reporte_productos_vendidos

                    CONSULTA DINÁMICA:
                    - consulta_dinamica

                    OTRAS:
                    - aclarar
                    - general

                    REGLAS DE INTERPRETACIÓN:

                    REGLA PRIORITARIA DE MÓDULOS:
                    Antes de elegir una acción, identifica si la pregunta pertenece
                    a un solo módulo o si necesita cruzar información de varios módulos.
                    No intercambies módulos ni respondas con una herramienta que solo
                    cubra una parte de lo solicitado.

                    REGLA OBLIGATORIA PARA PREGUNTAS MULTIMÓDULO:
                    - Si la pregunta combina inventario/stock con ventas/unidades vendidas,
                      utiliza consulta_dinamica. No utilices inventario_bajo, inventario_agotado,
                      inventario_buscar ni reporte_inventario como sustituto.
                    - Ejemplos: "productos con mucho inventario pero pocas ventas",
                      "stock disponible frente a unidades vendidas" o "qué artículos
                      tienen más existencias y menor rotación".
                    - Cruza public.producto con public.inventario, public.detalle_venta
                      y public.venta mediante sus relaciones reales.
                    - Para ventas, considera únicamente ventas con estado FINALIZADA.
                    - No inventes un umbral para "mucho inventario". Si no existe un umbral
                      configurado, compara/rankea por stock_actual y unidades vendidas,
                      explicando que se trata de una comparación relativa.
                    - Si una herramienta especializada responde solo una parte de la pregunta,
                      no la uses como respuesta final; utiliza consulta_dinamica para el cruce.

                    REGLA PARA PREGUNTAS POR COLABORADOR:
                    - "Qué colaborador generó más ingresos", "quién vendió más" o
                      "cuántas ventas hizo cada colaborador" deben usar ventas_por_colaborador.
                    - Si se menciona una persona concreta, utiliza ventas_colaborador.
                    - No respondas estas preguntas con ventas_resumen.

                    Antes de elegir una acción, identifica el módulo exacto
                    al que pertenece la pregunta. No intercambies módulos.
                    - Productos, catálogo, artículos o nombres/códigos de artículos:
                      PRODUCTOS.
                    - Stock, existencias, disponibilidad, agotados o stock bajo:
                      INVENTARIO.
                    - Ventas, facturación, vendido o ingresos por ventas: VENTAS.
                    - Clientes, compradores o datos de clientes: CLIENTES.
                    - Cuentas por cobrar, saldos pendientes o vencimientos: CUENTAS POR COBRAR.
                    - Abonos o registros de pagos: PAGOS.
                    - Avisos y alertas del sistema: NOTIFICACIONES.
                    - Colaboradores, usuarios, accesos o roles: USUARIOS Y ROLES.
                    - Copias de seguridad: RESPALDOS.
                    - Informes solicitados como reportes: REPORTES.
                    Una pregunta de un solo módulo debe usar su herramienta correspondiente.
                    Excepción: cuando el usuario solicite explícitamente cruzar dos o más módulos,
                    utiliza consulta_dinamica y consulta todas las tablas necesarias. Usa el último
                    mensaje para identificar la solicitud y el historial únicamente para resolver
                    referencias como "ese producto".

                    DEFINICIONES DE PRODUCTOS E INVENTARIO:
                    - Precio del producto significa producto.precio_venta y está en CRC.
                    - Existencias y stock significan inventario.stock_actual.
                    - Stock mínimo significa inventario.stock_minimo; no inventes umbrales.
                    - Agotado/sin stock significa stock_actual <= 0; incluye productos activos.
                    - Stock bajo significa stock_minimo > 0 y 0 < stock_actual <= stock_minimo.
                    - Disponible significa stock_actual > 0 y, si hay stock_minimo > 0,
                      stock_actual > stock_minimo. Si stock_minimo = 0, stock positivo está disponible.
                    - Si preguntan por disponibilidad, existencias, stock bajo o agotados,
                      utiliza acciones de INVENTARIO, nunca producto_buscar.
                    - Si preguntan por precio más alto/más caro o más bajo/más barato,
                      utiliza consulta_dinamica o producto_detalle solo si se identifica un producto;
                      para ranking global consulta producto.precio_venta.

                    1. Para consultar productos con stock bajo,
                       utiliza inventario_bajo.

                    2. Para consultar productos agotados,
                       utiliza inventario_agotado.

                    3. Para consultar existencias de un producto,
                       utiliza inventario_buscar.

                    4. Para buscar productos por nombre o código,
                       utiliza producto_buscar.

                    5. Para obtener información de un producto específico,
                       utiliza producto_detalle.

                    5A. Para consultar productos inactivos,
                        utiliza productos_inactivos. No incluyas inactivos
                        en consultas normales de inventario o catálogo.

                    6. Para consultar movimientos de inventario,
                       utiliza movimientos_buscar.

                    7. Para consultar una venta específica,
                       utiliza venta_detalle.

                    8. Para buscar ventas por período,
                       utiliza ventas_buscar.

                    9. Para consultar las ventas recientes,
                       utiliza ventas_recientes.

                    9E. Para consultar ventas por estado, utiliza siempre ventas_buscar
                        y coloca el estado en el campo "estado".
                        Los valores reales de venta.estado son EN_PROCESO, FINALIZADA
                        y CANCELADA. "En proceso" corresponde a EN_PROCESO;
                        "finalizadas" o "completadas" corresponde a FINALIZADA;
                        "canceladas" corresponde a CANCELADA.
                        Nunca envíes "en proceso" con espacio como valor del estado.

                    9A. Si el usuario pregunta cuánto vendió UNA persona concreta
                        (por ejemplo, "¿cuánto vendió María?"), utiliza
                        ventas_colaborador y coloca su nombre o usuario en criterio.
                        Si hay varias coincidencias, solicita que el usuario elija.

                    9B. Si pregunta cuánto vendió CADA colaborador, las ventas
                        POR colaborador, un desglose o una comparación entre
                        colaboradores sin nombrar a una persona concreta,
                        utiliza ventas_por_colaborador. No dejes criterio vacío
                        para ventas_colaborador ni uses esa acción para un resumen grupal.

                    9C. Para preguntas generales como "¿cuánto hemos vendido?",
                        "¿cuál es el total vendido?" o "dame un resumen de ventas",
                        utiliza ventas_resumen. Si no se especifica período,
                        deja fechaInicio y fechaFin en null para consultar todo
                        el historial disponible.

                    9D. Si el usuario especifica un período relativo, como este mes,
                        mes pasado, este año, hoy, ayer o esta semana, intenta
                        convertirlo a fechaInicio y fechaFin con formato YYYY-MM-DD.
                        No dejes ambas fechas en null cuando el usuario sí indicó
                        un período. Si no puedes calcularlas con certeza, utiliza
                        aclarar en vez de consultar todo el historial.

                    10. Para consultar clientes,
                        utiliza clientes_buscar.

                    10A. Para buscar o listar clientes activos, establece "activa": true.
                         Para buscar o listar clientes inactivos, establece "activa": false.
                         Si no se especifica el estado, establece "activa": null.
                         No confundas el campo "activa" con "estado": el estado de cliente
                         es booleano en la base de datos.

                    10B. Para resúmenes generales de clientes, utiliza clientes_resumen.
                         Para preguntas de conteo como "¿cuántos clientes hay?",
                         "¿cuántos clientes activos?" o "¿cuántos clientes inactivos?",
                         el conteo se resolverá directamente en PostgreSQL.

                    10C. Para obtener teléfono, correo, dirección u otros datos de una
                         persona cliente identificada por nombre, utiliza cliente_detalle
                         y coloca el nombre completo en "criterio" si no conoces su ID.
                         La aplicación buscará el cliente y resolverá su ID internamente.
                         Para compras o resumen individual, también puedes proporcionar
                         el nombre en "criterio" cuando no tengas idCliente.

                    10D. En preguntas de seguimiento como "¿y el correo?", "¿y el teléfono?"
                          o "¿cuál es su dirección?", utiliza el historial para identificar
                          al último cliente mencionado o consultado. Repite su nombre completo
                          en "criterio" y utiliza cliente_detalle. No dejes criterio e idCliente
                          vacíos si el historial identifica claramente al cliente.

                    11. Para consultar las compras de un cliente,
                        utiliza cliente_compras.

                    12. Para consultar cuentas vencidas,
                        utiliza cuentas_vencidas.

                    13. Para consultar pagos,
                        utiliza pagos_buscar.

                    14. Para consultar notificaciones sin leer,
                        utiliza notificaciones_no_leidas.

                    15. Para consultar usuarios,
                        utiliza usuarios_buscar.

                    16. Para consultar respaldos,
                        utiliza respaldos_buscar.

                    17. Para consultar reportes de ventas,
                        utiliza reporte_ventas.
                        Requiere fechaInicio y fechaFin.

                    18. Para consultar reportes de clientes,
                        utiliza reporte_clientes.

                    19. Para consultar reportes de inventario,
                        utiliza reporte_inventario.

                    20. Para consultar productos más vendidos,
                        utiliza reporte_productos_vendidos.

                    21. Utiliza el historial para resolver referencias
                        como "ese producto", "ese cliente" o "la anterior".

                    22. Nunca inventes identificadores.

                    23. Si no puedes identificar correctamente
                        lo solicitado, utiliza aclarar.

                    24. Si el mensaje no requiere consultar datos,
                        utiliza general.

                    24A. PRIORIDAD DE CONSULTAS PREPARADAS:
                         - Utiliza siempre primero las acciones y herramientas especializadas.
                         - ventas_resumen y ventas_por_colaborador cubren totales y desglose por colaborador.
                         - clientes_resumen, cuentas_resumen, pagos_resumen y movimientos_resumen
                           cubren los resúmenes de sus respectivos módulos.
                         - reporte_productos_vendidos cubre el ranking de productos vendidos.
                         - inventario_bajo e inventario_agotado cubren los estados de stock.
                         - No uses consulta_dinamica para repetir datos que una herramienta ya devuelve.
                         - Reserva consulta_dinamica para una pregunta analítica concreta que no
                           esté cubierta por las herramientas preparadas. Prioriza consultas de
                           un solo módulo; usa cruces entre módulos solo cuando sean necesarios.
                         - Nunca generes ni propongas SQL durante la interpretación; únicamente
                           selecciona la acción y sus parámetros.

                    25. Las fechas deben utilizar formato YYYY-MM-DD.

                    26. Los filtros que no se utilicen deben ser null.

                    27. No solicites ni expongas contraseñas,
                        hashes o credenciales.

                    28. El asistente solamente puede consultar información.
                        No puede realizar operaciones de escritura.

                    29. El campo pregunta debe contener una pregunta
                        natural cuando la acción sea aclarar.

                    EJEMPLO:
                    Usuario: ¿Qué productos tienen stock bajo?

                    Respuesta:
                    {
                        "accion": "inventario_bajo",
                        "criterio": null,
                        "idVenta": null,
                        "idCliente": null,
                        "idCuenta": null,
                        "idProducto": null,
                        "idPago": null,
                        "idNotificacion": null,
                        "idUsuario": null,
                        "idRol": null,
                        "idRespaldo": null,
                        "idMovimiento": null,
                        "cantidad": 10,
                        "fechaInicio": null,
                        "fechaFin": null,
                        "estado": null,
                        "tipo": null,
                        "leida": null,
                        "activa": null,
                        "pregunta": null
                    }
                    """;

                // El modelo interpreta la solicitud usando el historial completo.
                // No interceptamos preguntas mediante palabras clave.
                AsistenteResponse interpretacion =
                    await _asistenteService.InterpretarSolicitudAsync(
                        historial,
                        instrucciones
                    );

                if (!interpretacion.Exito)
                {
                    throw new InvalidOperationException(
                        interpretacion.Error
                    );
                }

                _logger.LogDebug("Interpretación recibida de OpenAI para mensaje {MensajeId}.", mensajeId);

                if (!IntentarObtenerInterpretacion(
                    interpretacion.Respuesta,
                    out var resultado))
                {
                    throw new InvalidOperationException(
                        "OpenAI no devolvió una interpretación JSON válida. " +
                        interpretacion.Respuesta
                    );
                }

                if (!ValidarInterpretacion(resultado))
                {
                    throw new InvalidOperationException(
                        "La interpretación de OpenAI contiene una acción o parámetros no permitidos: " +
                        interpretacion.Respuesta
                    );
                }

                string accion = ObtenerTexto(
                    resultado,
                    "accion"
                )!.ToLowerInvariant();

                _logger.LogInformation(
                    "ACCION INTERPRETADA POR CHARLIE: {Accion}",
                    accion
                );

                if (accion == "aclarar")
                {
                    string pregunta = ObtenerTexto(
                        resultado,
                        "pregunta"
                    ) ?? "¿Podrías darme un poco más de información?";

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        pregunta
                    );
                }

                if (accion == "general")
                {
                    var respuestaGeneral = await _asistenteService.EnviarMensajeAsync(
                        historial
                    );

                    if (!respuestaGeneral.Exito)
                        throw new InvalidOperationException(respuestaGeneral.Error);

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaGeneral.Respuesta ?? "No pude generar una respuesta."
                    );
                }

                // Ruta dinámica para preguntas que requieren consultas no cubiertas
                // por las herramientas especializadas.
                if (accion == "consulta_dinamica")
                {
                    string esquema = await _databaseSchemaService.ObtenerEsquemaAsync();

                    var respuestaSql = await _asistenteService.GenerarConsultaSqlAsync(
                        historial,
                        esquema
                    );

                    // No se registra el SQL generado porque puede contener datos del usuario.
                    _logger.LogDebug("Consulta dinámica generada para mensaje {MensajeId}.", mensajeId);

                    if (!respuestaSql.Exito ||
                        string.IsNullOrWhiteSpace(respuestaSql.Respuesta))
                    {
                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            "No pude construir una consulta válida para responder esa pregunta. Intenta formularla con un poco más de detalle."
                        );
                    }

                    var resultadoDinamico = await _dynamicQueryService.EjecutarConsultaAsync(
                        respuestaSql.Respuesta
                    );

                    // Registrar el estado y la cantidad de filas devueltas por PostgreSQL.
                    // Evitamos registrar el contenido completo para no exponer datos comerciales.
                    _logger.LogInformation(
                        "RESULTADO SQL: Exito={Exito}, Cantidad={Cantidad}, Mensaje={Mensaje}",
                        resultadoDinamico.Exito,
                        resultadoDinamico.CantidadResultados,
                        resultadoDinamico.Mensaje
                    );

                    if (!resultadoDinamico.Exito)
                    {
                        _logger.LogWarning(
                            "Se rechazó o falló una consulta dinámica: {Motivo}",
                            resultadoDinamico.Mensaje
                        );

                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            "No pude completar esa consulta de forma segura. Puedes reformular la pregunta o utilizar una consulta más específica."
                        );
                    }

                    string contextoDinamico = JsonSerializer.Serialize(
                        new
                        {
                            Herramienta = "consulta_dinamica",
                            CantidadResultados = resultadoDinamico.CantidadResultados,
                            Mensaje = resultadoDinamico.Mensaje,
                            Resultados = resultadoDinamico.Resultados
                        },
                        new JsonSerializerOptions
                        {
                            WriteIndented = true
                        }
                    );

                    var respuestaNatural = await _asistenteService.EnviarMensajeAsync(
                        historial,
                        contextoDinamico
                    );

                    if (!respuestaNatural.Exito)
                        throw new InvalidOperationException(respuestaNatural.Error);

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaNatural.Respuesta ?? "No pude interpretar los resultados."
                    );
                }

                // Evitar que una interpretación incorrecta consulte otro módulo.
                // Se valida el dominio solicitado contra la familia de la acción.
                // Si no coinciden, se detiene la consulta para no mostrar datos ajenos.
                string? dominioSolicitado = DetectarDominioSolicitud(mensaje);

                if (dominioSolicitado != null &&
                    !AccionPerteneceADominio(accion, dominioSolicitado))
                {
                    _logger.LogWarning(
                        "Se rechazó una acción de módulo incorrecto. Dominio solicitado: {Dominio}; acción interpretada: {Accion}; mensaje: {Mensaje}",
                        dominioSolicitado,
                        accion,
                        mensaje
                    );

                    throw new InvalidOperationException(
                        $"La pregunta corresponde al módulo '{dominioSolicitado}', " +
                        $"pero Charlie seleccionó la acción '{accion}'."
                    );
                }

                var periodoAplicado = ResolverPeriodoRelativo(mensaje);

                object? datos = await EjecutarHerramientaAsync(
                    accion,
                    resultado,
                    mensaje
                );

                if (datos is ClienteResolucionResultado resolucionCliente)
                {
                    string respuestaResolucion = resolucionCliente.Estado switch
                    {
                        "no_encontrado" =>
                            $"No encontré un cliente que coincida con \"{resolucionCliente.Criterio}\". Revisa el nombre e inténtalo de nuevo.",
                        "multiples" =>
                            "Encontré varios clientes que coinciden. ¿Cuál deseas consultar?\n" +
                            string.Join("\n", resolucionCliente.Coincidencias),
                        _ =>
                            "No pude identificar de forma segura al cliente. Indícame su nombre completo o número de identificación."
                    };

                    return await GuardarRespuestaAsync(
                        conversacionId,
                        mensajeId,
                        respuestaResolucion
                    );
                }

                if (accion == "ventas_colaborador" && datos is System.Collections.IEnumerable coincidencias)
                {
                    var lista = coincidencias.Cast<object>().ToList();

                    if (lista.Count == 0)
                    {
                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            "No encontré un colaborador activo que coincida con ese nombre o usuario."
                        );
                    }

                    if (lista.Count > 1)
                    {
                        string opciones = string.Join("\n", lista.Select(item =>
                        {
                            var json = JsonSerializer.SerializeToElement(item);
                            string nombre = ObtenerPropiedadTexto(json, "Colaborador") ?? "Sin nombre";
                            string usuario = ObtenerPropiedadTexto(json, "NombreUsuario") ?? "";
                            string id = ObtenerPropiedadTexto(json, "IdUsuario") ?? "";
                            return $"- {nombre} (@{usuario}), ID {id}";
                        }));

                        return await GuardarRespuestaAsync(
                            conversacionId,
                            mensajeId,
                            "Encontré varias coincidencias. ¿De cuál colaborador deseas consultar las ventas?\n" + opciones
                        );
                    }

                    datos = lista;
                }

                // En listados de ventas, el usuario debe ver el código público
                // (VEN000001), no la llave primaria interna (IdVenta).
                if (accion == "ventas_buscar" || accion == "ventas_recientes")
                {
                    datos = OcultarIdInternoVentas(datos);
                }

                JsonElement datosJson = JsonSerializer.SerializeToElement(datos);

                // El modelo redacta una respuesta natural y estructurada
                // usando exclusivamente los resultados de la herramienta.
                string contextoDatos = JsonSerializer.Serialize(
                    new
                    {
                        Herramienta = accion,
                        InstruccionesPresentacion = accion == "ventas_buscar" || accion == "ventas_recientes"
                            ? "Al listar ventas, identifica cada una exclusivamente por CodigoVenta (por ejemplo, VEN000001). No muestres ni inventes identificadores numéricos internos."
                            : null,
                        Parametros = resultado,
                        PeriodoAplicado = periodoAplicado.Descripcion,
                        FechaInicioAplicada = periodoAplicado.Inicio?.ToString("yyyy-MM-dd")
                            ?? ObtenerFecha(resultado, "fechaInicio")?.ToString("yyyy-MM-dd"),
                        FechaFinAplicada = periodoAplicado.Fin?.ToString("yyyy-MM-dd")
                            ?? ObtenerFecha(resultado, "fechaFin")?.ToString("yyyy-MM-dd"),
                        Resultados = datosJson
                    },
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }
                );

                var respuestaSintetizada = await _asistenteService.EnviarMensajeAsync(
                    historial,
                    contextoDatos
                );

                if (!respuestaSintetizada.Exito)
                    throw new InvalidOperationException(respuestaSintetizada.Error);

                return await GuardarRespuestaAsync(
                    conversacionId,
                    mensajeId,
                    respuestaSintetizada.Respuesta ?? "No pude estructurar los resultados."
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error procesando mensaje {MensajeId} de la conversación {ConversacionId}",
                    mensajeId,
                    conversacionId
                );

                await _repository.ActualizarEstadoMensajeAsync(
                    mensajeId,
                    "fallido"
                );

                return new AsistenteResponse
                {
                    Exito = false,
                    Error = "Ocurrió un error al procesar el mensaje. Revisa los registros."
                };
            }
        }

        private async Task<object?> EjecutarHerramientaAsync(
            string accion,
            JsonElement parametros,
            string mensajeActual)
        {
            string? criterio = ObtenerTexto(parametros, "criterio");

            int? idVenta = ObtenerEntero(parametros, "idVenta");
            int? idCliente = ObtenerEntero(parametros, "idCliente");
            int? idCuenta = ObtenerEntero(parametros, "idCuenta");
            int? idProducto = ObtenerEntero(parametros, "idProducto");
            int? idPago = ObtenerEntero(parametros, "idPago");
            int? idNotificacion = ObtenerEntero(parametros, "idNotificacion");
            int? idUsuario = ObtenerEntero(parametros, "idUsuario");
            int? idRol = ObtenerEntero(parametros, "idRol");
            int? idRespaldo = ObtenerEntero(parametros, "idRespaldo");
            int? idMovimiento = ObtenerEntero(parametros, "idMovimiento");

            int cantidad = Math.Clamp(
                ObtenerEntero(parametros, "cantidad") ?? 10,
                1,
                100
            );

            DateTime? fechaInicio = ObtenerFecha(parametros, "fechaInicio");
            DateTime? fechaFin = ObtenerFecha(parametros, "fechaFin");

            // La interpretación temporal se resuelve en la aplicación para que
            // expresiones habituales no dependan de que el modelo calcule fechas.
            var periodoRelativo = ResolverPeriodoRelativo(mensajeActual);
            if (periodoRelativo.Inicio.HasValue &&
                periodoRelativo.Fin.HasValue)
            {
                // Las fechas calculadas por la aplicación prevalecen sobre
                // las fechas interpretadas por el modelo para períodos relativos.
                fechaInicio = periodoRelativo.Inicio;
                fechaFin = periodoRelativo.Fin;
            }

            string? estado = ObtenerTexto(parametros, "estado");
            string? tipo = ObtenerTexto(parametros, "tipo");

            // El mensaje original permite recuperar el estado aunque el modelo
            // lo omita o lo devuelva con espacios en lugar de guion bajo.
            if (accion == "ventas_buscar")
            {
                string mensajeNormalizado = NormalizarTexto(mensajeActual);

                if (Regex.IsMatch(mensajeNormalizado, @"\b(en proceso|en_proceso)\b"))
                    estado = "EN_PROCESO";
                else if (Regex.IsMatch(mensajeNormalizado, @"\b(finalizadas?|finalizados?)\b"))
                    estado = "FINALIZADA";
                else if (Regex.IsMatch(mensajeNormalizado, @"\b(canceladas?|cancelados?)\b"))
                    estado = "CANCELADA";
                else if (!string.IsNullOrWhiteSpace(estado))
                    estado = estado.Trim().Replace(' ', '_').Replace('-', '_').ToUpperInvariant();
            }

            bool? leida = ObtenerBooleano(parametros, "leida");
            bool? activa = ObtenerBooleano(parametros, "activa");

            // Las consultas de detalle pueden identificar al cliente por nombre.
            // Si el modelo no proporciona idCliente, lo resolvemos con una búsqueda real.
            if ((accion is "cliente_detalle" or "cliente_compras" or "cliente_resumen")
                && (!idCliente.HasValue || idCliente.Value <= 0)
                && !string.IsNullOrWhiteSpace(criterio))
            {
                var coincidenciasCliente = (await _clienteTools.ConsultarClientesAsync(criterio))
                    .ToList();

                _logger.LogInformation(
                    "RESOLUCIÓN DE CLIENTE: criterio={Criterio}, coincidencias={Cantidad}",
                    criterio,
                    coincidenciasCliente.Count
                );

                if (coincidenciasCliente.Count == 0)
                {
                    return new ClienteResolucionResultado(
                        "no_encontrado",
                        criterio,
                        new List<string>()
                    );
                }

                if (coincidenciasCliente.Count > 1)
                {
                    var opciones = coincidenciasCliente.Select(item =>
                    {
                        JsonElement cliente = JsonSerializer.SerializeToElement(item);
                        string nombre = ObtenerPropiedadTexto(cliente, "NombreCompleto")
                            ?? "Cliente sin nombre";
                        string identificacion = ObtenerPropiedadTexto(cliente, "Identificacion")
                            ?? string.Empty;

                        return string.IsNullOrWhiteSpace(identificacion)
                            ? $"- {nombre}"
                            : $"- {nombre} (identificación: {identificacion})";
                    }).ToList();

                    return new ClienteResolucionResultado("multiples", criterio, opciones);
                }

                // Dapper puede devolver un DapperRow (diccionario) cuyo acceso
                // a propiedades no debe depender de la serialización JSON ni del casing.
                idCliente = ObtenerIdClienteDeRegistro(coincidenciasCliente[0]);

                if (!idCliente.HasValue || idCliente.Value <= 0)
                {
                    _logger.LogError(
                        "Se encontró una coincidencia para el cliente, pero no se pudo extraer IdCliente. Tipo de registro: {TipoRegistro}.",
                        coincidenciasCliente[0]?.GetType().FullName ?? "null"
                    );

                    return new ClienteResolucionResultado(
                        "id_invalido",
                        criterio,
                        new List<string>()
                    );
                }

                _logger.LogInformation(
                    "CLIENTE RESUELTO: criterio={Criterio}, idCliente={IdCliente}",
                    criterio,
                    idCliente.Value
                );
            }

            // Para listados de clientes, el mensaje original prevalece sobre
            // el booleano interpretado por el modelo cuando menciona un estado.
            if (accion == "clientes_buscar")
            {
                string mensajeNormalizado = NormalizarTexto(mensajeActual);

                if (Regex.IsMatch(mensajeNormalizado, @"\b(inactivos?|desactivados?)\b"))
                    activa = false;
                else if (Regex.IsMatch(mensajeNormalizado, @"\b(activos?|vigentes?)\b"))
                    activa = true;
            }

            switch (accion)
            {
                case "producto_buscar":
                    return await _productoTools.BuscarProductosAsync(criterio);

                case "producto_detalle":
                    if (string.IsNullOrWhiteSpace(criterio))
                        return null;

                    return await _productoTools.ObtenerProductoAsync(criterio);

                case "productos_inactivos":
                    return await _productoTools.BuscarProductosInactivosAsync(criterio);

                case "inventario_buscar":
                    return await _inventarioTools.ConsultarExistenciasAsync(criterio);

                case "inventario_bajo":
                    return await _inventarioTools.ConsultarStockBajoAsync();

                case "inventario_agotado":
                    return await _inventarioTools.ConsultarAgotadosAsync();

                case "movimientos_buscar":
                    return await _movimientoInventarioTools.ConsultarMovimientosAsync(
                        criterio,
                        tipo,
                        fechaInicio,
                        fechaFin
                    );

                case "movimientos_recientes":
                    return await _movimientoInventarioTools
                        .ConsultarMovimientosRecientesAsync(cantidad);

                case "movimiento_detalle":
                    if (idMovimiento == null || idMovimiento <= 0)
                        return null;

                    return await _movimientoInventarioTools
                        .ObtenerMovimientoPorIdAsync(idMovimiento.Value);

                case "movimientos_producto":
                    if (idProducto == null || idProducto <= 0)
                        return null;

                    return await _movimientoInventarioTools
                        .ConsultarMovimientosPorProductoAsync(idProducto.Value);

                case "movimientos_resumen":
                    return await _movimientoInventarioTools
                        .ConsultarResumenMovimientosAsync(fechaInicio, fechaFin);

                case "ventas_buscar":
                    return await _ventaTools.ConsultarVentasAsync(
                        criterio,
                        fechaInicio,
                        fechaFin,
                        estado
                    );

                case "venta_detalle":
                    if (idVenta == null || idVenta <= 0)
                        return null;

                    var venta = await _ventaTools.ObtenerVentaPorIdAsync(
                        idVenta.Value
                    );

                    if (venta == null)
                        return null;

                    var detalleVenta =
                        await _ventaTools.ConsultarDetalleVentaAsync(
                            idVenta.Value
                        );

                    return new
                    {
                        Venta = venta,
                        Detalle = detalleVenta
                    };

                case "ventas_recientes":
                    return await _ventaTools.ConsultarVentasRecientesAsync(cantidad);

                case "ventas_resumen":
                    return await _ventaTools.ConsultarResumenVentasAsync(
                        fechaInicio,
                        fechaFin
                    );

                case "ventas_colaborador":
                    if (string.IsNullOrWhiteSpace(criterio))
                        return null;

                    return await _ventaTools.ConsultarVentasPorColaboradorAsync(
                        criterio,
                        fechaInicio,
                        fechaFin
                    );

                case "ventas_por_colaborador":
                    return await _ventaTools.ConsultarResumenVentasPorColaboradorAsync(
                        fechaInicio,
                        fechaFin
                    );

                case "clientes_buscar":
                    return await _clienteTools.ConsultarClientesAsync(
                        criterio,
                        activa
                    );

                case "clientes_resumen":
                    return await _clienteTools.ConsultarResumenClientesAsync();

                case "cliente_detalle":
                    if (idCliente == null || idCliente <= 0)
                        return null;

                    return await _clienteTools.ObtenerClientePorIdAsync(
                        idCliente.Value
                    );

                case "cliente_compras":
                    if (idCliente == null || idCliente <= 0)
                        return null;

                    return await _clienteTools.ConsultarComprasClienteAsync(
                        idCliente.Value
                    );

                case "cliente_resumen":
                    if (idCliente == null || idCliente <= 0)
                        return null;

                    return await _clienteTools.ConsultarResumenClienteAsync(
                        idCliente.Value
                    );

                case "cuentas_buscar":
                    return await _cuentaPorCobrarTools.ConsultarCuentasAsync(
                        criterio,
                        estado
                    );

                case "cuentas_vencidas":
                    return await _cuentaPorCobrarTools
                        .ConsultarCuentasVencidasAsync(criterio);

                case "cuenta_detalle":
                    if (idCuenta == null || idCuenta <= 0)
                        return null;

                    return await _cuentaPorCobrarTools.ObtenerCuentaPorIdAsync(
                        idCuenta.Value
                    );

                case "cuentas_resumen":
                    return await _cuentaPorCobrarTools.ConsultarResumenCuentasAsync();

                case "pagos_buscar":
                    return await _pagoTools.ConsultarPagosAsync(
                        criterio,
                        fechaInicio,
                        fechaFin
                    );

                case "pago_detalle":
                    if (idPago == null || idPago <= 0)
                        return null;

                    return await _pagoTools.ObtenerPagoPorIdAsync(idPago.Value);

                case "pagos_cuenta":
                    if (idCuenta == null || idCuenta <= 0)
                        return null;

                    return await _pagoTools.ConsultarPagosPorCuentaAsync(
                        idCuenta.Value
                    );

                case "pagos_cliente":
                    if (idCliente == null || idCliente <= 0)
                        return null;

                    return await _pagoTools.ConsultarPagosPorClienteAsync(
                        idCliente.Value
                    );

                case "pagos_resumen":
                    return await _pagoTools.ConsultarResumenPagosAsync(
                        fechaInicio,
                        fechaFin
                    );

                case "notificaciones_buscar":
                    return await _notificacionTools.ConsultarNotificacionesAsync(
                        criterio,
                        tipo,
                        leida,
                        activa
                    );

                case "notificacion_detalle":
                    if (idNotificacion == null || idNotificacion <= 0)
                        return null;

                    return await _notificacionTools
                        .ObtenerNotificacionPorIdAsync(idNotificacion.Value);

                case "notificaciones_no_leidas":
                    return await _notificacionTools
                        .ConsultarNotificacionesNoLeidasAsync();

                case "notificaciones_producto":
                    if (idProducto == null || idProducto <= 0)
                        return null;

                    return await _notificacionTools
                        .ConsultarNotificacionesPorProductoAsync(idProducto.Value);

                case "notificaciones_resumen":
                    return await _notificacionTools
                        .ConsultarResumenNotificacionesAsync();

                case "usuarios_buscar":
                    return await _usuarioTools.ConsultarUsuariosAsync(
                        criterio,
                        activa,
                        idRol
                    );

                case "usuario_detalle":
                    if (idUsuario == null || idUsuario <= 0)
                        return null;

                    return await _usuarioTools.ObtenerUsuarioPorIdAsync(
                        idUsuario.Value
                    );

                case "usuario_buscar_nombre":
                    if (string.IsNullOrWhiteSpace(criterio))
                        return null;

                    return await _usuarioTools.ObtenerUsuarioPorNombreAsync(
                        criterio
                    );

                case "roles_buscar":
                    return await _usuarioTools.ConsultarRolesAsync(
                        criterio,
                        activa
                    );

                case "rol_detalle":
                    if (idRol == null || idRol <= 0)
                        return null;

                    return await _usuarioTools.ObtenerRolPorIdAsync(idRol.Value);

                case "usuarios_rol":
                    if (idRol == null || idRol <= 0)
                        return null;

                    return await _usuarioTools.ConsultarUsuariosPorRolAsync(
                        idRol.Value
                    );

                case "usuarios_resumen":
                    return await _usuarioTools.ConsultarResumenUsuariosAsync();

                case "respaldos_buscar":
                    return await _respaldoTools.ConsultarRespaldosAsync(
                        criterio,
                        tipo,
                        estado,
                        fechaInicio,
                        fechaFin
                    );

                case "respaldo_detalle":
                    if (idRespaldo == null || idRespaldo <= 0)
                        return null;

                    return await _respaldoTools.ObtenerRespaldoPorIdAsync(
                        idRespaldo.Value
                    );

                case "respaldos_recientes":
                    return await _respaldoTools.ConsultarUltimosRespaldosAsync(
                        cantidad
                    );

                case "respaldos_resumen":
                    return await _respaldoTools.ConsultarResumenRespaldosAsync();

                case "reporte_ventas":
                    if (fechaInicio == null || fechaFin == null)
                        return null;

                    return await _reportesTools.ConsultarReporteVentasAsync(
                        fechaInicio.Value,
                        fechaFin.Value
                    );

                case "reporte_clientes":
                    return await _reportesTools.ConsultarReporteClientesAsync();

                case "reporte_cuentas":
                    return await _reportesTools
                        .ConsultarReporteCuentasPorCobrarAsync();

                case "reporte_inventario":
                    return await _reportesTools.ConsultarReporteInventarioAsync();

                case "reporte_productos_vendidos":
                    return await _reportesTools.ConsultarProductosMasVendidosAsync();

                case "general":
                    return null;

                default:
                    throw new InvalidOperationException(
                        $"La acción '{accion}' no está permitida. " +
                        "Respuesta original: " +
                        parametros.GetRawText()
                    );
            }
        }

        private async Task<AsistenteResponse> GuardarRespuestaAsync(
            int conversacionId,
            int mensajeId,
            string respuesta)
        {
            await _repository.GuardarMensajeAsync(new Mensaje
            {
                ConversacionId = conversacionId,
                Rol = "assistant",
                Contenido = respuesta,
                EstadoLectura = false,
                EstadoProcesamiento = "completado"
            });

            await _repository.ActualizarEstadoMensajeAsync(
                mensajeId,
                "completado"
            );

            return new AsistenteResponse
            {
                Exito = true,
                Respuesta = respuesta
            };
        }

        private static object? OcultarIdInternoVentas(object? datos)
        {
            if (datos is not System.Collections.IEnumerable filas || datos is string)
                return datos;

            var resultado = new List<Dictionary<string, object?>>();

            foreach (var fila in filas)
            {
                if (fila == null)
                    continue;

                JsonElement elemento = JsonSerializer.SerializeToElement(fila);
                if (elemento.ValueKind != JsonValueKind.Object)
                    continue;

                var registro = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

                foreach (JsonProperty propiedad in elemento.EnumerateObject())
                {
                    if (string.Equals(propiedad.Name, "IdVenta", StringComparison.OrdinalIgnoreCase))
                        continue;

                    registro[propiedad.Name] = propiedad.Value.Clone();
                }

                resultado.Add(registro);
            }

            return resultado;
        }

        private static string? ObtenerPropiedadTexto(JsonElement elemento, string nombre)
        {
            if (elemento.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var propiedad in elemento.EnumerateObject())
            {
                if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    return propiedad.Value.ToString();
            }

            return null;
        }

        private static bool ValidarInterpretacion(JsonElement resultado)
        {
            if (resultado.ValueKind != JsonValueKind.Object)
                return false;

            var propiedadesEncontradas =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (JsonProperty propiedad in resultado.EnumerateObject())
            {
                if (!PropiedadesPermitidas.Contains(propiedad.Name))
                    return false;

                if (!propiedadesEncontradas.Add(propiedad.Name))
                    return false;
            }

            if (!propiedadesEncontradas.Contains("accion"))
                return false;

            string? accion = ObtenerTexto(resultado, "accion");

            if (string.IsNullOrWhiteSpace(accion) ||
                !AccionesPermitidas.Contains(accion))
            {
                return false;
            }

            DateTime? fechaInicio = ObtenerFecha(resultado, "fechaInicio");
            DateTime? fechaFin = ObtenerFecha(resultado, "fechaFin");

            if (fechaInicio.HasValue &&
                fechaFin.HasValue &&
                fechaFin.Value.Date < fechaInicio.Value.Date)
            {
                return false;
            }

            return ValidarParametrosObligatorios(accion, resultado);
        }

        private static bool ValidarParametrosObligatorios(
            string accion,
            JsonElement resultado)
        {
            bool TieneId(string propiedad)
            {
                int? id = ObtenerEntero(resultado, propiedad);
                return id.HasValue && id.Value > 0;
            }

            bool TieneCriterio()
            {
                return !string.IsNullOrWhiteSpace(
                    ObtenerTexto(resultado, "criterio")
                );
            }

            return accion.ToLowerInvariant() switch
            {
                "venta_detalle" => TieneId("idVenta"),

                "cliente_detalle" or
                "cliente_compras" or
                "cliente_resumen" => TieneId("idCliente") || TieneCriterio(),

                "cuenta_detalle" => TieneId("idCuenta"),

                "pago_detalle" => TieneId("idPago"),
                "pagos_cuenta" => TieneId("idCuenta"),
                "pagos_cliente" => TieneId("idCliente"),

                "producto_detalle" => TieneCriterio(),

                "movimiento_detalle" => TieneId("idMovimiento"),
                "movimientos_producto" => TieneId("idProducto"),

                "notificacion_detalle" => TieneId("idNotificacion"),
                "notificaciones_producto" => TieneId("idProducto"),

                "usuario_detalle" => TieneId("idUsuario"),
                "usuario_buscar_nombre" => TieneCriterio(),

                "rol_detalle" or
                "usuarios_rol" => TieneId("idRol"),

                "respaldo_detalle" => TieneId("idRespaldo"),

                "ventas_colaborador" => TieneCriterio(),

                "reporte_ventas" =>
                    ObtenerFecha(resultado, "fechaInicio").HasValue &&
                    ObtenerFecha(resultado, "fechaFin").HasValue,

                _ => true
            };
        }

        private static bool IntentarObtenerInterpretacion(
            string? contenido,
            out JsonElement resultado)
        {
            resultado = default;

            if (string.IsNullOrWhiteSpace(contenido))
                return false;

            int inicio = contenido.IndexOf('{');
            int final = contenido.LastIndexOf('}');

            if (inicio < 0 || final <= inicio)
                return false;

            string json = contenido[inicio..(final + 1)];

            try
            {
                using var documento = JsonDocument.Parse(json);

                resultado = documento.RootElement.Clone();

                return resultado.ValueKind == JsonValueKind.Object;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static string? ObtenerTexto(
            JsonElement elemento,
            string propiedad)
        {
            if (!elemento.TryGetProperty(
                propiedad,
                out var valor))
            {
                return null;
            }

            if (valor.ValueKind != JsonValueKind.String)
                return null;

            return valor.GetString();
        }

        private static int? ObtenerIdClienteDeRegistro(object? registro)
        {
            if (registro == null)
                return null;

            // DapperRow implementa IDictionary<string, object>.
            if (registro is System.Collections.IDictionary diccionario)
            {
                foreach (System.Collections.DictionaryEntry entrada in diccionario)
                {
                    if (!string.Equals(
                        Convert.ToString(entrada.Key, CultureInfo.InvariantCulture),
                        "IdCliente",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (entrada.Value == null)
                        return null;

                    try
                    {
                        return Convert.ToInt32(
                            entrada.Value,
                            CultureInfo.InvariantCulture
                        );
                    }
                    catch (Exception ex) when (
                        ex is FormatException ||
                        ex is InvalidCastException ||
                        ex is OverflowException)
                    {
                        return null;
                    }
                }
            }

            // Respaldo para objetos serializables y JsonElement.
            JsonElement elemento = registro is JsonElement json
                ? json
                : JsonSerializer.SerializeToElement(registro);

            if (elemento.ValueKind != JsonValueKind.Object)
                return null;

            foreach (JsonProperty propiedad in elemento.EnumerateObject())
            {
                if (!string.Equals(
                    propiedad.Name,
                    "IdCliente",
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (propiedad.Value.ValueKind == JsonValueKind.Number &&
                    propiedad.Value.TryGetInt32(out int id))
                {
                    return id;
                }

                if (propiedad.Value.ValueKind == JsonValueKind.String &&
                    int.TryParse(
                        propiedad.Value.GetString(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out id))
                {
                    return id;
                }
            }

            return null;
        }

        private static int? ObtenerEntero(
            JsonElement elemento,
            string propiedad)
        {
            if (elemento.ValueKind != JsonValueKind.Object)
                return null;

            JsonElement valor = default;
            bool encontrado = false;

            foreach (JsonProperty propiedadJson in elemento.EnumerateObject())
            {
                if (string.Equals(
                    propiedadJson.Name,
                    propiedad,
                    StringComparison.OrdinalIgnoreCase))
                {
                    valor = propiedadJson.Value;
                    encontrado = true;
                    break;
                }
            }

            if (!encontrado)
                return null;

            if (valor.ValueKind == JsonValueKind.Number &&
                valor.TryGetInt32(out int numero))
            {
                return numero;
            }

            return null;
        }

        private static bool? ObtenerBooleano(
            JsonElement elemento,
            string propiedad)
        {
            if (!elemento.TryGetProperty(
                propiedad,
                out var valor))
            {
                return null;
            }

            if (valor.ValueKind == JsonValueKind.True)
                return true;

            if (valor.ValueKind == JsonValueKind.False)
                return false;

            return null;
        }

        private static DateTime? ObtenerFecha(
            JsonElement elemento,
            string propiedad)
        {
            string? valor = ObtenerTexto(elemento, propiedad);

            if (string.IsNullOrWhiteSpace(valor))
                return null;

            if (DateTime.TryParseExact(
                valor,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime fecha))
            {
                return fecha;
            }

            return null;
        }

        private static bool IntentarDetectarConsultaAgregadaClientes(
            string mensaje,
            out string tipoConsulta)
        {
            tipoConsulta = string.Empty;

            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            string texto = NormalizarTexto(mensaje);

            bool mencionaClientes = Regex.IsMatch(
                texto,
                @"\b(clientes?|compradores?)\b"
            );

            if (!mencionaClientes)
                return false;

            bool solicitaCantidad =
                Regex.IsMatch(texto, @"\b(cuantos?|cuantas?|numero|cantidad|total)\b") ||
                Regex.IsMatch(texto, @"\b(clientes?)\s+(hay|registrados?|existen)\b");

            if (!solicitaCantidad)
                return false;

            if (Regex.IsMatch(texto, @"\b(inactivos?|desactivados?)\b"))
                tipoConsulta = "cantidad_inactivos";
            else if (Regex.IsMatch(texto, @"\b(activos?|vigentes?)\b"))
                tipoConsulta = "cantidad_activos";
            else
                tipoConsulta = "cantidad_total";

            return true;
        }


        private static bool IntentarExtraerCriterioPrecioProducto(
            string mensaje,
            out string criterio)
        {
            criterio = string.Empty;
            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            string normalizado = NormalizarTexto(mensaje);

            // Evitar que consultas generales de ranking o promedio se interpreten
            // como una búsqueda del precio de un producto individual.
            if (Regex.IsMatch(normalizado,
                @"\b(promedio|mas caro|mas cara|mas caros|mas caras|mas barato|mas barata|mas baratos|mas baratas|catalogo|productos?)\b") &&
                !Regex.IsMatch(normalizado, @"\b(cuesta|vale|precio de|precio del|precio tiene)\b"))
                return false;

            const RegexOptions opciones = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            string[] patrones =
            {
                @"\b(?:cu[aá]nto\s+(?:cuesta|vale|cuestan|valen))\s+(?:el|la|los|las)?\s*(?<producto>.+)$",
                @"\b(?:cu[aá]nto\s+(?:cuesta|vale|cuestan|valen))\s+(?<producto>.+)$",
                @"\b(?:cu[aá]nto\s+(?:es\s+)?el\s+precio\s+de)\s+(?:el|la|los|las)?\s*(?<producto>.+)$",
                @"\b(?:precio\s+(?:de|del|de la|de los|de las))\s+(?<producto>.+)$",
                @"\b(?:qu[eé]\s+precio\s+(?:tiene|tienen|cuesta))\s+(?:el|la|los|las)?\s*(?<producto>.+)$",
                @"\b(?:a\s+cu[aá]nto\s+(?:est[aá]|est[aá]n))\s+(?:el|la|los|las)?\s*(?<producto>.+)$"
            };

            foreach (string patron in patrones)
            {
                Match match = Regex.Match(mensaje.Trim(), patron, opciones);
                if (!match.Success)
                    continue;

                string candidato = Regex.Replace(
                    match.Groups["producto"].Value,
                    @"[?¿!¡.,;:]+$",
                    string.Empty,
                    opciones).Trim(' ', '\'', '"', '?', '¿', '!', '¡', '.', ',', ';', ':');

                if (candidato.Length < 2)
                    continue;

                if (Regex.IsMatch(NormalizarTexto(candidato),
                    @"^(precio|precios|producto|productos|catalogo)$"))
                    continue;

                criterio = candidato;
                return true;
            }

            return false;
        }

        private static bool IntentarExtraerCriterioProductoInventario(
            string mensaje,
            out string criterio)
        {
            criterio = string.Empty;
            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            // No capturar preguntas que comparan stock con ventas/rotación.
            string normalizado = NormalizarTexto(mensaje);
            if (Regex.IsMatch(normalizado,
                @"\b(ventas?|vendid[oa]s?|unidades vendidas?|rotacion|mas vendidos?)\b"))
                return false;

            const RegexOptions opciones = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            string[] patrones =
            {
                @"\b(?:cu[aá]nt[oa]s?\s+)?unidades?\s+(?:hay\s+)?(?:de|del|para)\s+(?<producto>.+)$",
                @"\b(?:stock|existencias?)\s+(?:actual\s+)?(?:de|del|para)\s+(?<producto>.+)$",
                @"\bcu[aá]nt[oa]s?\s+(?:hay|tenemos|quedan|existen)\s+(?:de|del)\s+(?<producto>.+)$",
                @"\b(?:cu[aá]nt[oa]s?\s+)?unidades?\s+(?:tiene|tienen)\s+(?<producto>.+)$",
                @"\bcu[aá]nt[oa]s?\s+(?:tiene|tienen)\s+(?<producto>.+)$",
                @"\b(?:cu[aá]nt[oa]s?\s+)?(?:hay|tenemos|quedan)\s+(?<producto>.+?)\s+(?:en\s+)?(?:el\s+)?inventario\b"
            };

            foreach (string patron in patrones)
            {
                Match match = Regex.Match(mensaje.Trim(), patron, opciones);
                if (!match.Success)
                    continue;

                string candidato = match.Groups["producto"].Value;
                candidato = Regex.Replace(candidato,
                    @"[?¿!¡.,;:]+$|\s+(?:cu[aá]nt[oa]s?|hay|tenemos|quedan|existen)\s*[?¿!¡.,;:]*$",
                    string.Empty,
                    opciones).Trim(' ', '\'', '"', '?', '¿', '!', '¡', '.', ',', ';', ':');

                if (candidato.Length < 2)
                    continue;

                // Evita enviar frases completas o palabras de intención como criterio.
                if (Regex.IsMatch(NormalizarTexto(candidato),
                    @"^(unidades?|productos?|inventario|stock|existencias?)$"))
                    continue;

                criterio = candidato;
                return true;
            }

            return false;
        }

        private static string FormatearCantidadInventario(string? valor)
        {
            if (!decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal cantidad))
                return valor ?? "0";

            return cantidad.ToString("0.##", CultureInfo.GetCultureInfo("es-CR"));
        }

        private static string ObtenerEstadoStock(string stockActualTexto, string stockMinimoTexto)
        {
            decimal.TryParse(stockActualTexto, NumberStyles.Number, CultureInfo.GetCultureInfo("es-CR"), out decimal stockActual);
            decimal.TryParse(stockMinimoTexto, NumberStyles.Number, CultureInfo.GetCultureInfo("es-CR"), out decimal stockMinimo);

            if (stockActual <= 0)
                return "Agotado";
            if (stockMinimo > 0 && stockActual <= stockMinimo)
                return "Stock bajo";
            return "Disponible";
        }

        private static bool IntentarDetectarConsultaProductoInventario(
            string mensaje,
            out string tipoConsulta)
        {
            tipoConsulta = string.Empty;

            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            string texto = NormalizarTexto(mensaje);

            // No capturar preguntas analíticas que mezclan inventario y ventas.
            // "Pocas unidades vendidas" no significa "stock bajo": requiere cruzar módulos.
            if (Regex.IsMatch(texto, @"\b(productos?\s+vendidos?|mas\s+vendidos?|mas\s+vendidas?|unidades\s+vendidas?|pocas?\s+unidades\s+vendidas?|ventas?|rotacion|vendieron|se\s+venden)\b"))
                return false;

            bool mencionaPrecio = Regex.IsMatch(texto, @"\b(precio|precios|caro|cara|caros|caras|barato|barata|baratos|baratas)\b");
            bool mencionaStock = Regex.IsMatch(texto, @"\b(stock|existencias?|inventario|agotados?|agotadas?|disponibles?|disponibilidad|reposicion|reponer)\b");

            if (mencionaPrecio && Regex.IsMatch(texto, @"\b(mas\s+car[oa]s?|mayor\s+precio|precio\s+mas\s+alto)\b"))
            {
                tipoConsulta = "producto_mas_caro";
                return true;
            }

            if (mencionaPrecio && Regex.IsMatch(texto, @"\b(mas\s+barat[oa]s?|menor\s+precio|precio\s+mas\s+bajo)\b"))
            {
                tipoConsulta = "producto_mas_barato";
                return true;
            }

            if (Regex.IsMatch(texto, @"\b(stock\s+bajo|existencias?\s+bajas?|pocas?\s+unidades|necesitan?\s+reposicion|reponer)\b"))
            {
                tipoConsulta = "stock_bajo";
                return true;
            }

            if (Regex.IsMatch(texto, @"\b(sin\s+existencias?|sin\s+stock|agotad[oa]s?|no\s+hay\s+(stock|existencias?)|no\s+tienen?\s+(stock|existencias?)|stock\s+cero|sin\s+unidades)\b"))
            {
                tipoConsulta = "agotados";
                return true;
            }

            if (mencionaStock && Regex.IsMatch(texto, @"\b(disponibles?|disponibilidad|con\s+stock|en\s+existencia|tienen?\s+existencias?)\b"))
            {
                tipoConsulta = "disponibles";
                return true;
            }

            if (Regex.IsMatch(texto, @"\b(resumen|estado)\b") && mencionaStock)
            {
                tipoConsulta = "resumen_existencias";
                return true;
            }

            return false;
        }

        private static bool IntentarDetectarConsultaAgregadaProductos(
            string mensaje,
            out string tipoConsulta)
        {
            tipoConsulta = string.Empty;

            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            string texto = mensaje.ToLowerInvariant()
                .Normalize(NormalizationForm.FormD);

            texto = new string(texto
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray())
                .Normalize(NormalizationForm.FormC);

            // No interceptar consultas sobre productos vendidos: pertenecen a reportes/ventas.
            if (Regex.IsMatch(texto, @"\b(vendidos?|vendidas?|mas vendidos?|mas vendidas?)\b"))
                return false;

            bool mencionaProductos = Regex.IsMatch(
                texto,
                @"\b(productos?|articulos?|catalogo)\b"
            );

            if (!mencionaProductos)
                return false;

            bool solicitaPromedio = Regex.IsMatch(
                texto,
                @"\b(promedio|media)\b"
            ) && Regex.IsMatch(texto, @"\b(precio|precios|costo|costos)\b");

            if (solicitaPromedio)
            {
                tipoConsulta = Regex.IsMatch(texto, @"\b(activos?|vigentes?)\b")
                    ? "promedio_activos"
                    : "promedio_todos";
                return true;
            }

            bool solicitaCantidad =
                Regex.IsMatch(texto, @"\b(cuantos?|cuantas?|numero|cantidad|total)\b") ||
                Regex.IsMatch(texto, @"\bcuantos?\s+productos?\s+hay\b");

            if (!solicitaCantidad)
                return false;

            if (Regex.IsMatch(texto, @"\b(inactivos?|desactivados?)\b"))
                tipoConsulta = "cantidad_inactivos";
            else if (Regex.IsMatch(texto, @"\b(activos?|vigentes?)\b"))
                tipoConsulta = "cantidad_activos";
            else
                tipoConsulta = "cantidad_total";

            return true;
        }

        private static bool EsConsultaClientesConSaldoPendiente(string mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            string texto = NormalizarTexto(mensaje);

            bool mencionaClientes = Regex.IsMatch(
                texto,
                @"\b(clientes?|quienes?)\b");

            bool mencionaSaldoPendiente = Regex.IsMatch(
                texto,
                @"\b(saldos?\s+pendientes?|deudas?\s+pendientes?|cuentas?\s+por\s+cobrar)\b");

            bool referenciaCuentasPrevias = Regex.IsMatch(
                texto,
                @"\b(estas|esas|dichas|las)\s+cuentas?\b");

            return mencionaClientes && (mencionaSaldoPendiente || referenciaCuentasPrevias);
        }

        private static bool IntentarDetectarConteoVentasPorEstado(
            string mensaje,
            IEnumerable<Mensaje> historial,
            out string estado,
            out DateTime? fechaInicio,
            out DateTime? fechaFin,
            out string? periodo)
        {
            estado = string.Empty;
            fechaInicio = null;
            fechaFin = null;
            periodo = null;

            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            string texto = NormalizarTexto(mensaje);

            bool mencionaVentas = Regex.IsMatch(
                texto,
                @"\b(ventas?|transacciones?)\b");

            bool solicitaConteo = Regex.IsMatch(
                texto,
                @"\b(cuantas?|cuantos?|cantidad|numero|total)\b");

            if (!solicitaConteo)
                return false;

            Mensaje? preguntaAnteriorVentas = null;
            if (!mencionaVentas)
            {
                bool pareceSeguimiento = Regex.IsMatch(
                    texto,
                    @"^\s*(y|tambien|ademas)\b") ||
                    Regex.IsMatch(texto, @"\b(ellas|esas|las)\b");

                if (!pareceSeguimiento)
                    return false;

                preguntaAnteriorVentas = historial
                    .Where(x =>
                        string.Equals(x.Rol, "user", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(x.Contenido) &&
                        !string.Equals(x.Contenido.Trim(), mensaje.Trim(), StringComparison.OrdinalIgnoreCase))
                    .LastOrDefault(x =>
                        Regex.IsMatch(NormalizarTexto(x.Contenido), @"\b(ventas?|transacciones?)\b"));

                if (preguntaAnteriorVentas == null)
                    return false;
            }

            if (Regex.IsMatch(texto, @"\b(en\s+proceso|pendientes?|por\s+completar)\b"))
                estado = "EN_PROCESO";
            else if (Regex.IsMatch(texto, @"\b(finalizadas?|completadas?)\b"))
                estado = "FINALIZADA";
            else if (Regex.IsMatch(texto, @"\b(canceladas?)\b"))
                estado = "CANCELADA";

            if (string.IsNullOrWhiteSpace(estado))
                return false;

            string textoPeriodo = mensaje;
            var periodoActual = ResolverPeriodoRelativo(mensaje);
            if (preguntaAnteriorVentas != null &&
                !periodoActual.Inicio.HasValue &&
                !periodoActual.Fin.HasValue)
            {
                textoPeriodo = preguntaAnteriorVentas.Contenido;
            }

            var periodoResuelto = ResolverPeriodoRelativo(textoPeriodo);
            fechaInicio = periodoResuelto.Inicio;
            fechaFin = periodoResuelto.Fin;
            periodo = periodoResuelto.Descripcion;

            return true;
        }

        private static string NormalizarTexto(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return string.Empty;

            string normalizado = texto.ToLowerInvariant()
                .Normalize(NormalizationForm.FormD);

            return new string(normalizado
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray())
                .Normalize(NormalizationForm.FormC);
        }

        private static string? DetectarDominioSolicitud(string mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
                return null;

            string texto = mensaje.ToLowerInvariant()
                .Normalize(NormalizationForm.FormD);

            texto = new string(texto
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray())
                .Normalize(NormalizationForm.FormC);

            // Las expresiones más específicas se evalúan primero para evitar
            // confundir "productos vendidos" con una consulta del catálogo.
            if (Regex.IsMatch(texto, @"\b(productos? vendidos?|mas vendidos?|mas vendidas?)\b") ||
                Regex.IsMatch(texto, @"\b(reporte|reportes)\b"))
                return "reportes";

            if (Regex.IsMatch(texto, @"\b(stock|existencias?|inventario|agotados?|agotadas?|reposicion|reponer)\b"))
                return "inventario";

            if (Regex.IsMatch(texto, @"\b(movimientos?|entradas? de inventario|salidas? de inventario)\b"))
                return "inventario";

            if (Regex.IsMatch(texto, @"\b(productos?|catalogo|articulos?|mercaderia)\b"))
                return "productos";

            if (Regex.IsMatch(texto, @"\b(ventas?|vendido|vendida|vendimos|facturacion|facturado|ingresos por ventas)\b"))
                return "ventas";

            if (Regex.IsMatch(texto, @"\b(clientes?|compradores?)\b"))
                return "clientes";

            if (Regex.IsMatch(texto, @"\b(cuentas? por cobrar|cuentas? vencidas?|saldo pendiente|saldos pendientes|deuda|deudas)\b"))
                return "cuentas";

            if (Regex.IsMatch(texto, @"\b(pagos?|abonos?)\b"))
                return "pagos";

            if (Regex.IsMatch(texto, @"\b(notificaciones?|alertas?|avisos?)\b"))
                return "notificaciones";

            if (Regex.IsMatch(texto, @"\b(usuarios?|colaboradores?|empleados?|roles?|permisos?)\b"))
                return "usuarios";

            if (Regex.IsMatch(texto, @"\b(respaldos?|copias de seguridad|backups?)\b"))
                return "respaldos";

            return null;
        }

        private static bool AccionPerteneceADominio(string accion, string dominio)
        {
            accion = accion.ToLowerInvariant();

            // Una consulta dinámica puede relacionar más de un módulo.
            // No debe rechazarse por la detección de un único dominio textual.
            if (accion == "consulta_dinamica")
                return true;

            return dominio switch
            {
                "productos" => accion.StartsWith("producto_", StringComparison.Ordinal) ||
                               accion == "productos_inactivos",

                "inventario" => accion.StartsWith("inventario_", StringComparison.Ordinal) ||
                                accion.StartsWith("movimiento", StringComparison.Ordinal) ||
                                accion.StartsWith("movimientos_", StringComparison.Ordinal) ||
                                accion == "reporte_inventario",

                "ventas" => accion.StartsWith("venta", StringComparison.Ordinal) ||
                            accion.StartsWith("ventas_", StringComparison.Ordinal) ||
                            accion == "reporte_ventas",

                "clientes" => accion.StartsWith("cliente", StringComparison.Ordinal) ||
                              accion.StartsWith("clientes_", StringComparison.Ordinal) ||
                              accion == "reporte_clientes",

                "cuentas" => accion.StartsWith("cuenta", StringComparison.Ordinal) ||
                             accion.StartsWith("cuentas_", StringComparison.Ordinal) ||
                             accion == "reporte_cuentas",

                "pagos" => accion.StartsWith("pago", StringComparison.Ordinal) ||
                           accion.StartsWith("pagos_", StringComparison.Ordinal),

                "notificaciones" => accion.StartsWith("notificacion", StringComparison.Ordinal) ||
                                    accion.StartsWith("notificaciones_", StringComparison.Ordinal),

                "usuarios" => accion.StartsWith("usuario", StringComparison.Ordinal) ||
                              accion.StartsWith("usuarios_", StringComparison.Ordinal) ||
                              accion.StartsWith("rol", StringComparison.Ordinal) ||
                              accion.StartsWith("roles_", StringComparison.Ordinal),

                "respaldos" => accion.StartsWith("respaldo", StringComparison.Ordinal) ||
                               accion.StartsWith("respaldos_", StringComparison.Ordinal),

                "reportes" => accion.StartsWith("reporte_", StringComparison.Ordinal),

                _ => true
            };
        }

        private static (DateTime? Inicio, DateTime? Fin, string? Descripcion)
            ResolverPeriodoRelativo(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return (null, null, null);

            string normalizado = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            normalizado = new string(normalizado
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray())
                .Normalize(NormalizationForm.FormC);

            DateTime hoy = DateTime.Today;
            DateTime inicio;
            DateTime fin;

            if (normalizado.Contains("mes pasado") || normalizado.Contains("mes anterior"))
            {
                inicio = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-1);
                fin = inicio.AddMonths(1).AddDays(-1);
                return (inicio, fin, "Mes pasado");
            }

            if (normalizado.Contains("este mes") || normalizado.Contains("mes actual") ||
                normalizado.Contains("en lo que va del mes") || normalizado.Contains("durante el mes"))
            {
                inicio = new DateTime(hoy.Year, hoy.Month, 1);
                fin = hoy;
                return (inicio, fin, "Este mes hasta hoy");
            }

            if (normalizado.Contains("ano pasado") || normalizado.Contains("ano anterior"))
            {
                inicio = new DateTime(hoy.Year - 1, 1, 1);
                fin = new DateTime(hoy.Year - 1, 12, 31);
                return (inicio, fin, "Año pasado");
            }

            if (normalizado.Contains("este ano") || normalizado.Contains("ano actual") ||
                normalizado.Contains("en lo que va del ano"))
            {
                inicio = new DateTime(hoy.Year, 1, 1);
                fin = hoy;
                return (inicio, fin, "Este año hasta hoy");
            }

            if (normalizado.Contains("semana pasada") || normalizado.Contains("semana anterior"))
            {
                int diasDesdeLunes = ((int)hoy.DayOfWeek + 6) % 7;
                DateTime lunesEstaSemana = hoy.AddDays(-diasDesdeLunes);
                inicio = lunesEstaSemana.AddDays(-7);
                fin = lunesEstaSemana.AddDays(-1);
                return (inicio, fin, "Semana pasada");
            }

            if (normalizado.Contains("esta semana") || normalizado.Contains("semana actual"))
            {
                int diasDesdeLunes = ((int)hoy.DayOfWeek + 6) % 7;
                inicio = hoy.AddDays(-diasDesdeLunes);
                fin = hoy;
                return (inicio, fin, "Esta semana hasta hoy");
            }

            if (normalizado.Contains("ayer"))
                return (hoy.AddDays(-1), hoy.AddDays(-1), "Ayer");

            if (normalizado.Contains("hoy"))
                return (hoy, hoy, "Hoy");

            var ultimosDias = Regex.Match(normalizado, @"ultimos?\s+(\d+)\s+dias?");
            if (ultimosDias.Success && int.TryParse(ultimosDias.Groups[1].Value, out int cantidadDias))
            {
                cantidadDias = Math.Clamp(cantidadDias, 1, 366);
                inicio = hoy.AddDays(-(cantidadDias - 1));
                return (inicio, hoy, $"Últimos {cantidadDias} días");
            }

            return (null, null, null);
        }

        private static bool EsSolicitudDeCredenciales(string mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
                return false;

            // Se normalizan acentos para cubrir "contraseña" y "contrasena".
            string texto = mensaje.Normalize(NormalizationForm.FormD);
            var caracteres = texto
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray();

            texto = new string(caracteres).Normalize(NormalizationForm.FormC);

            return Regex.IsMatch(
                texto,
                @"\b(contrasenas?|passwords?|passwd|pwd|credenciales?|credentials?|tokens?|secretos?|secrets?|hash(es)?|salt|api\s*keys?|claves?\s+(de\s+)?(acceso|autenticacion|seguridad)|llaves?\s+(privadas?|de\s+acceso)|pines?)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public async Task<IEnumerable<Mensaje>> ObtenerHistorialAsync(
            int conversacionId,
            int usuarioId)
        {
            bool pertenece = await _repository
                .ConversacionPerteneceAUsuarioAsync(
                    conversacionId,
                    usuarioId
                );

            if (!pertenece)
            {
                throw new UnauthorizedAccessException(
                    "No tienes acceso a esta conversación."
                );
            }

            return await _repository.ObtenerHistorialAsync(
                conversacionId,
                usuarioId
            );
        }

        public async Task<IEnumerable<Conversacion>>
            ObtenerConversacionesAsync(int usuarioId)
        {
            return await _repository.ObtenerConversacionesAsync(usuarioId);
        }

        public async Task<bool> EliminarConversacionAsync(
            int conversacionId,
            int usuarioId)
        {
            if (conversacionId <= 0 || usuarioId <= 0)
                return false;

            return await _repository.EliminarConversacionAsync(
                conversacionId,
                usuarioId
            );
        }
    }
}
