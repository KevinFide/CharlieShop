
using CharlieShop.Data;
using CharlieShop.Models;
using Dapper;
using Microsoft.Extensions.DependencyInjection;

namespace CharlieShop.Services
{
    public class BackupSchedulerService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<BackupSchedulerService> _logger;

        private readonly TimeSpan _interval =
            TimeSpan.FromSeconds(30);

        public BackupSchedulerService(
            IServiceScopeFactory scopeFactory,
            ILogger<BackupSchedulerService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Servicio de respaldos automáticos iniciado.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();

                    var db = scope.ServiceProvider
                        .GetRequiredService<DbConnection>();

                    var backupService = scope.ServiceProvider
                        .GetRequiredService<BackupService>();

                    await VerificarProgramacionAsync(
                        db,
                        backupService,
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error al ejecutar el programador de respaldos.");
                }

                try
                {
                    await Task.Delay(_interval, stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }

            _logger.LogInformation(
                "Servicio de respaldos automáticos detenido.");
        }

        private async Task VerificarProgramacionAsync(
            DbConnection db,
            BackupService backupService,
            CancellationToken cancellationToken)
        {
            using var connection = db.CreateConnection();

            var configuracion =
                connection.QuerySingleOrDefault<BackupSchedule>(
                """
                SELECT
                    id AS Id,
                    habilitado AS Habilitado,
                    frecuencia AS Frecuencia,
                    hora_programada AS HoraProgramada,
                    dia_semana AS DiaSemana,
                    ultima_ejecucion AS UltimaEjecucion
                FROM configuracion_respaldo
                WHERE id = 1;
                """);

            if (configuracion == null ||
                !configuracion.Habilitado)
                return;

            var ahora = ObtenerHoraCostaRica();

            // Evitar ejecutar más de una vez durante el mismo día.
            if (configuracion.UltimaEjecucion?.Date == ahora.Date)
                return;

            // Comprobar que se haya alcanzado la hora programada.
            if (ahora.TimeOfDay < configuracion.HoraProgramada)
                return;

            bool correspondeEjecutar =
                configuracion.Frecuencia == "DIARIA" ||
                (configuracion.Frecuencia == "SEMANAL" &&
                 (int)ahora.DayOfWeek == configuracion.DiaSemana);

            if (!correspondeEjecutar)
                return;

            _logger.LogInformation(
                "Iniciando respaldo automático programado.");

            // Ejecutar el respaldo.
            BackupRecord resultado;

            try
            {
                resultado = await backupService.CrearRespaldoAsync(
                    null,
                    "PROGRAMADO",
                    cancellationToken);
            }
            catch (BackupOperationInProgressException)
            {
                // Existe una operación manual o una restauración en curso.
                // Se reintentará en la siguiente revisión del programador.
                _logger.LogInformation(
                    "Se omitió el respaldo automático porque existe otra operación de respaldo o restauración en curso.");
                return;
            }

            // Actualizar la última ejecución solamente si el respaldo
            // se generó y verificó correctamente.
            using var updateConnection = db.CreateConnection();

            updateConnection.Execute(
                """
                UPDATE configuracion_respaldo
                SET ultima_ejecucion = @Fecha
                WHERE id = 1;
                """,
                new { Fecha = ahora });

            _logger.LogInformation(
                "Respaldo automático completado. ID: {Id}",
                resultado.IdRespaldo);
        }

        private static DateTime ObtenerHoraCostaRica()
        {
            TimeZoneInfo zona;

            try
            {
                zona = TimeZoneInfo.FindSystemTimeZoneById(
                    "America/Costa_Rica");
            }
            catch (TimeZoneNotFoundException)
            {
                zona = TimeZoneInfo.FindSystemTimeZoneById(
                    "Central America Standard Time");
            }

            return TimeZoneInfo.ConvertTime(
                DateTimeOffset.UtcNow,
                zona).DateTime;
        }
    }
}
