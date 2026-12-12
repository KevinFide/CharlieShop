
using CharlieShop.Data;
using CharlieShop.Models;
using CharlieShop.Services;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;

namespace CharlieShop.Controllers
{
    [Authorize(Roles = "ADMINISTRADOR")]
    public class RespaldosController : Controller
    {
        private readonly BackupService _backupService;
        private readonly DbConnection _dbConnection;
        private readonly ILogger<RespaldosController> _logger;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        public RespaldosController(
            BackupService backupService,
            DbConnection dbConnection,
            ILogger<RespaldosController> logger,
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _backupService = backupService;
            _dbConnection = dbConnection;
            _logger = logger;
            _configuration = configuration;
            _environment = environment;
        }

        // Mostrar el módulo de respaldos
        [HttpGet]
        public IActionResult Index()
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                var configuracion =
                    connection.QuerySingleOrDefault<BackupSchedule>(
                    """
                    SELECT
                        id AS Id,
                        habilitado AS Habilitado,
                        frecuencia AS Frecuencia,
                        hora_programada AS HoraProgramada,
                        dia_semana AS DiaSemana,
                        ultima_ejecucion AS UltimaEjecucion,
                        fecha_actualizacion AS FechaActualizacion,
                        usuario_actualizacion AS UsuarioActualizacion
                    FROM configuracion_respaldo
                    WHERE id = 1;
                    """);

                var respaldos = connection.Query<BackupRecord>(
                    """
                    SELECT
                        id_respaldo AS IdRespaldo,
                        fecha_hora AS FechaHora,
                        tipo AS Tipo,
                        ruta_archivo AS RutaArchivo,
                        estado AS Estado,
                        observaciones AS Observaciones,
                        usuario_id AS UsuarioId
                    FROM respaldo
                    ORDER BY fecha_hora DESC;
                    """).ToList();

                var restauraciones =
                    connection.Query<RestoreHistoryRecord>(
                    """
                    SELECT
                        id_historial_restauracion AS IdHistorialRestauracion,
                        fecha_hora AS FechaHora,
                        estado AS Estado,
                        observaciones AS Observaciones,
                        ruta_archivo AS Archivo,
                        NULL::text AS Usuario
                    FROM historial_restauracion
                    ORDER BY fecha_hora DESC;
                    """).ToList();

                var model = new BackupIndexViewModel
                {
                    Configuracion = configuracion ?? new BackupSchedule(),
                    Respaldos = respaldos,
                    Restauraciones = restauraciones
                };

                return View(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al cargar el módulo de respaldos.");

                TempData["Error"] =
                    "No fue posible cargar la información de respaldos.";

                return View(new BackupIndexViewModel());
            }
        }

        // Guardar configuración de respaldos automáticos
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarConfiguracion(
            BackupSchedule configuracion)
        {
            if (configuracion.Frecuencia != "DIARIA" &&
                configuracion.Frecuencia != "SEMANAL")
            {
                TempData["Error"] =
                    "La frecuencia seleccionada no es válida.";

                return RedirectToAction(nameof(Index));
            }

            if (configuracion.HoraProgramada < TimeSpan.Zero ||
                configuracion.HoraProgramada >= TimeSpan.FromDays(1) ||
                configuracion.DiaSemana < 0 ||
                configuracion.DiaSemana > 6)
            {
                TempData["Error"] =
                    "La hora o el día seleccionado no son válidos.";

                return RedirectToAction(nameof(Index));
            }

            try
            {
                using var connection = _dbConnection.CreateConnection();

                var usuarioId = ObtenerUsuarioId();

                connection.Execute(
                    """
                    UPDATE configuracion_respaldo
                    SET
                        habilitado = @Habilitado,
                        frecuencia = @Frecuencia,
                        hora_programada = @HoraProgramada,
                        dia_semana = @DiaSemana,
                        fecha_actualizacion = @FechaActualizacion,
                        usuario_actualizacion = @UsuarioId
                    WHERE id = 1;
                    """,
                    new
                    {
                        configuracion.Habilitado,
                        configuracion.Frecuencia,
                        configuracion.HoraProgramada,
                        configuracion.DiaSemana,
                        FechaActualizacion = DateTime.Now,
                        UsuarioId = usuarioId
                    });

                TempData["Mensaje"] =
                    "La configuración se guardó correctamente.";
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al guardar la configuración de respaldos.");

                TempData["Error"] =
                    "No fue posible guardar la configuración.";
            }

            return RedirectToAction(nameof(Index));
        }

        // Generar respaldo manual
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearManual(
            CancellationToken cancellationToken)
        {
            try
            {
                var backup =
                    await _backupService.CrearRespaldoAsync(
                        ObtenerUsuarioId(),
                        "MANUAL",
                        cancellationToken);

                TempData["Mensaje"] =
                    $"Respaldo #{backup.IdRespaldo} generado y verificado correctamente.";
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al generar respaldo manual.");

                TempData["Error"] =
                    "No fue posible generar el respaldo. " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        // Mostrar la confirmación de restauración de un respaldo válido.
        [HttpGet]
        public IActionResult ConfirmarRestauracion(int id)
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                var backup = connection.QuerySingleOrDefault<BackupRecord>(
                    """
                    SELECT
                        id_respaldo AS IdRespaldo,
                        fecha_hora AS FechaHora,
                        tipo AS Tipo,
                        ruta_archivo AS RutaArchivo,
                        estado AS Estado,
                        observaciones AS Observaciones,
                        usuario_id AS UsuarioId
                    FROM respaldo
                    WHERE id_respaldo = @Id;
                    """,
                    new { Id = id });

                if (backup == null)
                {
                    TempData["Error"] = "No se encontró el respaldo solicitado.";
                    return RedirectToAction(nameof(Index));
                }

                if (!string.Equals(
                    backup.Estado,
                    "VALIDO",
                    StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "Solo se pueden restaurar respaldos con estado VALIDO.";
                    return RedirectToAction(nameof(Index));
                }

                // Un respaldo INVALIDO ya fue eliminado o venció por retención.
                // No se vuelve a procesar ni se agregan observaciones repetidas.
                if (string.Equals(
                    backup.Estado,
                    "INVALIDO",
                    StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Mensaje"] =
                        $"El respaldo #{id} ya está invalidado; no es necesario eliminarlo nuevamente.";
                    return RedirectToAction(nameof(Index));
                }

                if (string.IsNullOrWhiteSpace(backup.RutaArchivo))
                {
                    TempData["Error"] = "El respaldo no tiene una ruta de archivo registrada.";
                    return RedirectToAction(nameof(Index));
                }

                var directorioConfigurado =
                    _configuration["BackupSettings:Directory"] ?? "App_Data/Backups";

                var directorioRespaldos = Path.GetFullPath(
                    directorioConfigurado,
                    _environment.ContentRootPath);

                var rutaArchivo = Path.GetFullPath(
                    backup.RutaArchivo,
                    _environment.ContentRootPath);

                // Mantener la misma restricción de directorio que la descarga.
                var rutaRelativa = Path.GetRelativePath(
                    directorioRespaldos,
                    rutaArchivo);

                if (Path.IsPathRooted(rutaRelativa) ||
                    rutaRelativa == ".." ||
                    rutaRelativa.StartsWith(
                        ".." + Path.DirectorySeparatorChar,
                        StringComparison.Ordinal) ||
                    rutaRelativa.StartsWith(
                        ".." + Path.AltDirectorySeparatorChar,
                        StringComparison.Ordinal))
                {
                    _logger.LogWarning(
                        "Se rechazó la confirmación del respaldo {BackupId}: la ruta está fuera del directorio permitido.",
                        id);

                    return Forbid();
                }

                if (!string.Equals(
                    Path.GetExtension(rutaArchivo),
                    ".backup",
                    StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "El archivo no tiene una extensión de respaldo permitida.";
                    return RedirectToAction(nameof(Index));
                }

                if (!System.IO.File.Exists(rutaArchivo))
                {
                    TempData["Error"] = "El archivo de respaldo ya no existe en el servidor.";
                    return RedirectToAction(nameof(Index));
                }

                // La vista ConfirmarRestauracion.cshtml recibe un BackupRecord.
                return View("ConfirmarRestauracion", backup);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al consultar el respaldo {BackupId} para restauración.",
                    id);

                TempData["Error"] = "No fue posible consultar el respaldo seleccionado.";
                return RedirectToAction(nameof(Index));
            }
        }


        // Ejecutar la restauración después de la confirmación del administrador.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Restaurar(
            int id,
            CancellationToken cancellationToken)
        {
            try
            {
                await _backupService.RestaurarRespaldoAsync(
                    id,
                    ObtenerUsuarioId(),
                    cancellationToken);

                TempData["Mensaje"] =
                    $"El respaldo #{id} se restauró correctamente. Se generó una copia preventiva antes de la operación.";
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "No fue posible restaurar el respaldo {BackupId}.",
                    id);

                TempData["Error"] =
                    "No fue posible completar la restauración. Revisa el historial de restauraciones.";
            }

            return RedirectToAction(nameof(Index));
        }

        // Eliminar el archivo físico, conservando el registro como evidencia histórica.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Eliminar(int id)
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                var backup = connection.QuerySingleOrDefault<BackupRecord>(
                    """
                    SELECT
                        id_respaldo AS IdRespaldo,
                        fecha_hora AS FechaHora,
                        tipo AS Tipo,
                        ruta_archivo AS RutaArchivo,
                        estado AS Estado,
                        observaciones AS Observaciones,
                        usuario_id AS UsuarioId
                    FROM respaldo
                    WHERE id_respaldo = @Id;
                    """,
                    new { Id = id });

                if (backup == null)
                {
                    TempData["Error"] = "No se encontró el respaldo que deseas eliminar.";
                    return RedirectToAction(nameof(Index));
                }

                if (string.IsNullOrWhiteSpace(backup.RutaArchivo))
                {
                    TempData["Error"] = "El respaldo no tiene una ruta de archivo registrada.";
                    return RedirectToAction(nameof(Index));
                }

                var directorioConfigurado =
                    _configuration["BackupSettings:Directory"] ?? "App_Data/Backups";

                var directorioRespaldos = Path.GetFullPath(
                    directorioConfigurado,
                    _environment.ContentRootPath);

                var rutaArchivo = Path.GetFullPath(
                    backup.RutaArchivo,
                    _environment.ContentRootPath);

                var rutaRelativa = Path.GetRelativePath(
                    directorioRespaldos,
                    rutaArchivo);

                if (Path.IsPathRooted(rutaRelativa) ||
                    rutaRelativa == ".." ||
                    rutaRelativa.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                    rutaRelativa.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
                {
                    _logger.LogWarning(
                        "Se rechazó la eliminación del respaldo {BackupId}: ruta fuera del directorio permitido.",
                        id);
                    return Forbid();
                }

                if (!string.Equals(
                    Path.GetExtension(rutaArchivo),
                    ".backup",
                    StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "El archivo no tiene una extensión de respaldo permitida.";
                    return RedirectToAction(nameof(Index));
                }

                var observacionEliminacion =
                    $"Archivo eliminado por el administrador el {DateTime.Now:dd/MM/yyyy HH:mm}.";

                // Actualización condicional para impedir duplicados incluso si
                // llegan dos solicitudes de eliminación casi al mismo tiempo.
                var respaldoInvalidado = connection.QuerySingleOrDefault<int?>(
                    """
                    UPDATE respaldo
                    SET
                        estado = 'INVALIDO',
                        observaciones = CASE
                            WHEN COALESCE(observaciones, '') = ''
                                THEN @Observacion
                            ELSE observaciones || ' ' || @Observacion
                        END
                    WHERE id_respaldo = @Id
                      AND estado <> 'INVALIDO'
                    RETURNING id_respaldo;
                    """,
                    new
                    {
                        Id = id,
                        Observacion = observacionEliminacion
                    });

                if (respaldoInvalidado == null)
                {
                    TempData["Mensaje"] =
                        $"El respaldo #{id} ya está invalidado; no se agregó otra observación.";
                    return RedirectToAction(nameof(Index));
                }

                if (System.IO.File.Exists(rutaArchivo))
                    System.IO.File.Delete(rutaArchivo);

                TempData["Mensaje"] =
                    $"Se eliminó el archivo del respaldo #{id}. El registro se conservó en el historial.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el respaldo {BackupId}.", id);
                TempData["Error"] =
                    "No fue posible eliminar el archivo del respaldo. " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        // Descargar un archivo de respaldo válido.
        [HttpGet]
        public IActionResult Descargar(int id)
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                var backup = connection.QuerySingleOrDefault<BackupRecord>(
                    """
                    SELECT
                        id_respaldo AS IdRespaldo,
                        fecha_hora AS FechaHora,
                        tipo AS Tipo,
                        ruta_archivo AS RutaArchivo,
                        estado AS Estado,
                        observaciones AS Observaciones,
                        usuario_id AS UsuarioId
                    FROM respaldo
                    WHERE id_respaldo = @Id;
                    """,
                    new { Id = id });

                if (backup == null)
                    return NotFound("No se encontró el respaldo solicitado.");

                if (!string.Equals(backup.Estado, "VALIDO", StringComparison.OrdinalIgnoreCase))
                    return BadRequest("Solo se pueden descargar respaldos con estado VALIDO.");

                if (string.IsNullOrWhiteSpace(backup.RutaArchivo))
                    return NotFound("El respaldo no tiene una ruta de archivo registrada.");

                var directorioConfigurado =
                    _configuration["BackupSettings:Directory"] ?? "App_Data/Backups";

                var directorioRespaldos = Path.GetFullPath(
                    directorioConfigurado,
                    _environment.ContentRootPath);

                var rutaArchivo = Path.GetFullPath(
                    backup.RutaArchivo,
                    _environment.ContentRootPath);

                // Impedir que una ruta manipulada permita descargar archivos fuera
                // del directorio destinado a los respaldos.
                var rutaRelativa = Path.GetRelativePath(directorioRespaldos, rutaArchivo);

                if (Path.IsPathRooted(rutaRelativa) ||
                    rutaRelativa == ".." ||
                    rutaRelativa.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                    rutaRelativa.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
                {
                    _logger.LogWarning(
                        "Se rechazó la descarga del respaldo {BackupId}: la ruta está fuera del directorio permitido.",
                        id);

                    return Forbid();
                }

                if (!string.Equals(Path.GetExtension(rutaArchivo), ".backup", StringComparison.OrdinalIgnoreCase))
                    return BadRequest("El archivo solicitado no tiene una extensión de respaldo permitida.");

                if (!System.IO.File.Exists(rutaArchivo))
                    return NotFound("El archivo de respaldo ya no existe en el servidor.");

                return PhysicalFile(
                    rutaArchivo,
                    "application/octet-stream",
                    Path.GetFileName(rutaArchivo),
                    enableRangeProcessing: true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al descargar el respaldo {BackupId}.", id);
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "No fue posible descargar el archivo de respaldo.");
            }
        }

        // Obtener identificador del administrador autenticado
        private int? ObtenerUsuarioId()
        {
            var id = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (int.TryParse(id, out int usuarioId))
                return usuarioId;

            return null;
        }
    }
}
