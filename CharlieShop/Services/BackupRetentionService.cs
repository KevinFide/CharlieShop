using Microsoft.Extensions.DependencyInjection;

namespace CharlieShop.Services
{
    /// <summary>
    /// Ejecuta diariamente la política de retención de respaldos.
    /// </summary>
    public sealed class BackupRetentionService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<BackupRetentionService> _logger;

        public BackupRetentionService(
            IServiceScopeFactory scopeFactory,
            ILogger<BackupRetentionService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Esperar un minuto al iniciar para permitir que la aplicación termine
            // de levantar sus servicios y conexiones.
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var backupService = scope.ServiceProvider
                        .GetRequiredService<BackupService>();

                    int cantidad = await backupService
                        .EliminarRespaldosProgramadosVencidosAsync(stoppingToken);

                    if (cantidad > 0)
                    {
                        _logger.LogInformation(
                            "La limpieza de retención eliminó {Cantidad} respaldo(s) programado(s).",
                            cantidad);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error durante la limpieza automática de respaldos vencidos.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
