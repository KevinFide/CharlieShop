using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CharlieShop.Data;
using CharlieShop.Models;
using CharlieShop.Services.Tools;
using Microsoft.Extensions.Logging;

namespace CharlieShop.Services
{
    public class AsistenteConversationService
    {
        private readonly AsistenteRepository _repository;
        private readonly AsistenteService _asistenteService;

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

        private readonly ILogger<AsistenteConversationService> _logger;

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
                "aclarar", "general"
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
            ILogger<AsistenteConversationService> logger)
        {
            _repository = repository;
            _asistenteService = asistenteService;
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
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                return new AsistenteResponse
                {
                    Exito = false,
                    Error = "El mensaje no puede estar vacío."
                };
            }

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

                    OTRAS:
                    - aclarar
                    - general

                    REGLAS DE INTERPRETACIÓN:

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

                // Registrar la respuesta original de Ollama.
                _logger.LogInformation(
                    "RESPUESTA ORIGINAL DE OLLAMA: {Respuesta}",
                    interpretacion.Respuesta
                );

                if (!IntentarObtenerInterpretacion(
                    interpretacion.Respuesta,
                    out var resultado))
                {
                    throw new InvalidOperationException(
                        "Ollama no devolvió una interpretación JSON válida. " +
                        interpretacion.Respuesta
                    );
                }

                if (!ValidarInterpretacion(resultado))
                {
                    throw new InvalidOperationException(
                        "La interpretación de Ollama contiene una acción o parámetros no permitidos: " +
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

                // Evitar que un error de interpretación mezcle dominios.
                // Esta comprobación no consulta datos ni construye SQL:
                // únicamente rechaza una herramienta claramente ajena
                // a la intención explícita del mensaje actual.
                string mensajeActualTexto = mensaje.Trim().ToLowerInvariant();
                if (mensajeActualTexto.Contains("usuario") &&
                    !accion.StartsWith("usuario", StringComparison.OrdinalIgnoreCase) &&
                    !accion.StartsWith("usuarios", StringComparison.OrdinalIgnoreCase) &&
                    accion is not "roles_buscar" and not "rol_detalle")
                {
                    throw new InvalidOperationException(
                        $"La intención menciona usuarios, pero Ollama seleccionó '{accion}'."
                    );
                }

                if ((mensajeActualTexto.Contains("venta") || mensajeActualTexto.Contains("vendido") ||
                     mensajeActualTexto.Contains("vendimos")) &&
                    !accion.StartsWith("venta", StringComparison.OrdinalIgnoreCase) &&
                    accion is not "reporte_ventas")
                {
                    throw new InvalidOperationException(
                        $"La intención menciona ventas, pero Ollama seleccionó '{accion}'."
                    );
                }

                var periodoAplicado = ResolverPeriodoRelativo(mensaje);

                object? datos = await EjecutarHerramientaAsync(
                    accion,
                    resultado,
                    mensaje
                );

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

                JsonElement datosJson = JsonSerializer.SerializeToElement(datos);

                // El modelo redacta una respuesta natural y estructurada
                // usando exclusivamente los resultados de la herramienta.
                string contextoDatos = JsonSerializer.Serialize(
                    new
                    {
                        Herramienta = accion,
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

            int cantidad = ObtenerEntero(parametros, "cantidad") ?? 10;

            DateTime? fechaInicio = ObtenerFecha(parametros, "fechaInicio");
            DateTime? fechaFin = ObtenerFecha(parametros, "fechaFin");

            // La interpretación temporal se resuelve en la aplicación para que
            // expresiones habituales no dependan de que el modelo calcule fechas.
            var periodoRelativo = ResolverPeriodoRelativo(mensajeActual);
            if (periodoRelativo.Inicio.HasValue &&
                periodoRelativo.Fin.HasValue &&
                !fechaInicio.HasValue && !fechaFin.HasValue)
            {
                fechaInicio = periodoRelativo.Inicio;
                fechaFin = periodoRelativo.Fin;
            }

            string? estado = ObtenerTexto(parametros, "estado");
            string? tipo = ObtenerTexto(parametros, "tipo");

            bool? leida = ObtenerBooleano(parametros, "leida");
            bool? activa = ObtenerBooleano(parametros, "activa");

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

            return !string.IsNullOrWhiteSpace(accion)
                   && AccionesPermitidas.Contains(accion);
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

        private static int? ObtenerEntero(
            JsonElement elemento,
            string propiedad)
        {
            if (!elemento.TryGetProperty(
                propiedad,
                out var valor))
            {
                return null;
            }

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
    }
}