
using CharlieShop.Data;
using CharlieShop.Models;
using Dapper;
using Npgsql;
using System.Diagnostics;

namespace CharlieShop.Services
{
    public class BackupService
    {
        private readonly DbConnection _dbConnection;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<BackupService> _logger;

        public BackupService(
            DbConnection dbConnection,
            IConfiguration configuration,
            IWebHostEnvironment environment,
            ILogger<BackupService> logger)
        {
            _dbConnection = dbConnection;
            _configuration = configuration;
            _environment = environment;
            _logger = logger;
        }

        // Generar respaldo manual o programado.
        // Bloqueo compartido para coordinar todas las operaciones de respaldo
        // dentro de esta instancia de Charlie Shop.
        private static readonly SemaphoreSlim OperacionRespaldoGate = new(1, 1);

        public async Task<BackupRecord> CrearRespaldoAsync(
            int? usuarioId,
            string tipo,
            CancellationToken cancellationToken = default,
            string? observacionesPersonalizadas = null)
        {
            if (!await OperacionRespaldoGate.WaitAsync(0, cancellationToken))
                throw new BackupOperationInProgressException();

            try
            {
                return await CrearRespaldoInternoAsync(
                    usuarioId, tipo, cancellationToken, observacionesPersonalizadas);
            }
            finally
            {
                OperacionRespaldoGate.Release();
            }
        }

        private async Task<BackupRecord> CrearRespaldoInternoAsync(
            int? usuarioId,
            string tipo,
            CancellationToken cancellationToken = default,
            string? observacionesPersonalizadas = null)
        {
            if (tipo != "MANUAL" && tipo != "PROGRAMADO")
            {
                throw new ArgumentException(
                    "Tipo de respaldo no válido. Use MANUAL o PROGRAMADO.",
                    nameof(tipo));
            }

            string carpeta = ObtenerDirectorioRespaldos();

            Directory.CreateDirectory(carpeta);

            string nombreArchivo =
                $"charlie_shop_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.backup";

            string rutaArchivo = Path.Combine(carpeta, nombreArchivo);

            bool respaldoGenerado = false;

            try
            {
                var proceso = CrearProceso("pg_dump");

                proceso.ArgumentList.Add("--format=custom");
                proceso.ArgumentList.Add("--no-owner");
                proceso.ArgumentList.Add("--no-privileges");
                proceso.ArgumentList.Add("--no-password");

                proceso.ArgumentList.Add("--file");
                proceso.ArgumentList.Add(rutaArchivo);

                // Se conservan los registros administrativos
                // al restaurar respaldos posteriormente.
                proceso.ArgumentList.Add("--exclude-table=public.respaldo");
                proceso.ArgumentList.Add("--exclude-table=public.configuracion_respaldo");
                proceso.ArgumentList.Add("--exclude-table=public.historial_restauracion");

                AgregarConexion(proceso);

                await EjecutarProcesoAsync(proceso, cancellationToken);

                respaldoGenerado = true;

                if (!File.Exists(rutaArchivo) ||
                    new FileInfo(rutaArchivo).Length == 0)
                {
                    throw new InvalidDataException(
                        "El archivo de respaldo no existe o está vacío.");
                }

                // Verificar que PostgreSQL reconozca el archivo.
                await ValidarRespaldoAsync(rutaArchivo, cancellationToken);

                return RegistrarRespaldo(
                    usuarioId,
                    rutaArchivo,
                    "VALIDO",
                    observacionesPersonalizadas ??
                        $"Respaldo {tipo.ToLowerInvariant()} generado y verificado correctamente.",
                    tipo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generando respaldo.");

                string estado = respaldoGenerado ? "INVALIDO" : "FALLIDO";

                if (!respaldoGenerado && File.Exists(rutaArchivo))
                {
                    try
                    {
                        File.Delete(rutaArchivo);
                    }
                    catch
                    {
                        _logger.LogWarning(
                            "No fue posible eliminar el archivo incompleto.");
                    }
                }

                RegistrarRespaldo(
                    usuarioId,
                    rutaArchivo,
                    estado,
                    ex.Message,
                    tipo);

                throw new InvalidOperationException(
                    "No fue posible generar o verificar el respaldo.",
                    ex);
            }
        }

        // Generar una copia preventiva antes de iniciar una restauración.
        // Se registra como MANUAL para conservar la compatibilidad con la
        // restricción existente de la tabla respaldo. También está sujeto a
        // la política general de retención de 30 días.
        public Task<BackupRecord> CrearRespaldoPreventivoAsync(
            int? usuarioId,
            CancellationToken cancellationToken = default)
        {
            return CrearRespaldoAsync(
                usuarioId,
                "MANUAL",
                cancellationToken,
                "Respaldo preventivo generado automáticamente antes de una restauración.");
        }

        // Aplicar la retención automática de 30 días a TODOS los respaldos,
        // independientemente de si son MANUALES o PROGRAMADOS.
        public async Task<int> EliminarRespaldosProgramadosVencidosAsync(
            CancellationToken cancellationToken = default)
        {
            if (!await OperacionRespaldoGate.WaitAsync(0, cancellationToken))
                throw new BackupOperationInProgressException();

            try
            {
                var limite = DateTime.Now.AddDays(-30);
                var directorioPermitido = ObtenerDirectorioRespaldos();

                using var connection = _dbConnection.CreateConnection();

                var vencidos = connection.Query<BackupRecord>(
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
                WHERE fecha_hora <= @Limite
                  AND estado <> 'INVALIDO'
                ORDER BY fecha_hora;
                """,
                    new { Limite = limite }).ToList();

                int eliminados = 0;

                foreach (var backup in vencidos)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        if (string.IsNullOrWhiteSpace(backup.RutaArchivo))
                            throw new InvalidDataException("El respaldo no tiene una ruta registrada.");

                        var rutaArchivo = Path.GetFullPath(
                            backup.RutaArchivo,
                            _environment.ContentRootPath);

                        var rutaRelativa = Path.GetRelativePath(
                            directorioPermitido,
                            rutaArchivo);

                        if (Path.IsPathRooted(rutaRelativa) ||
                            rutaRelativa == ".." ||
                            rutaRelativa.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                            rutaRelativa.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
                        {
                            throw new UnauthorizedAccessException(
                                "La ruta del respaldo está fuera del directorio autorizado.");
                        }

                        if (!string.Equals(
                            Path.GetExtension(rutaArchivo),
                            ".backup",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException(
                                "El archivo no tiene una extensión de respaldo permitida.");
                        }

                        if (File.Exists(rutaArchivo))
                            File.Delete(rutaArchivo);

                        var observacion = $"Retención automática: archivo eliminado al superar 30 días ({DateTime.Now:dd/MM/yyyy HH:mm}).";

                        connection.Execute(
                            """
                        UPDATE respaldo
                        SET
                            estado = 'INVALIDO',
                            observaciones = CASE
                                WHEN COALESCE(observaciones, '') = ''
                                    THEN @Observacion
                                ELSE observaciones || ' ' || @Observacion
                            END
                        WHERE id_respaldo = @Id;
                        """,
                            new
                            {
                                Id = backup.IdRespaldo,
                                Observacion = observacion
                            });

                        eliminados++;
                        _logger.LogInformation(
                            "Se eliminó automáticamente el respaldo {BackupId} por superar la retención de 30 días.",
                            backup.IdRespaldo);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(
                            ex,
                            "No fue posible aplicar la retención al respaldo {BackupId}.",
                            backup.IdRespaldo);
                    }
                }

                return eliminados;
            }
            finally
            {
                OperacionRespaldoGate.Release();
            }
        }


        // Restaurar un respaldo conservando las tablas administrativas del módulo.
        public async Task RestaurarRespaldoAsync(
            int respaldoId,
            int? usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (!await OperacionRespaldoGate.WaitAsync(0, cancellationToken))
                throw new BackupOperationInProgressException();

            try
            {
                await RestaurarRespaldoInternoAsync(respaldoId, usuarioId, cancellationToken);
            }
            finally
            {
                OperacionRespaldoGate.Release();
            }
        }

        private async Task RestaurarRespaldoInternoAsync(
            int respaldoId,
            int? usuarioId,
            CancellationToken cancellationToken = default)
        {
            string rutaArchivo = string.Empty;
            bool relacionesDesactivadas = false;
            bool restauracionIniciada = false;

            try
            {
                using (var connection = _dbConnection.CreateConnection())
                {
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
                        new { Id = respaldoId });

                    if (backup == null)
                        throw new InvalidOperationException("No se encontró el respaldo solicitado.");

                    if (!string.Equals(backup.Estado, "VALIDO", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Solo se pueden restaurar respaldos con estado VALIDO.");

                    if (string.IsNullOrWhiteSpace(backup.RutaArchivo))
                        throw new InvalidDataException("El respaldo no tiene una ruta registrada.");

                    string directorioPermitido = ObtenerDirectorioRespaldos();
                    rutaArchivo = Path.GetFullPath(backup.RutaArchivo, _environment.ContentRootPath);
                    string rutaRelativa = Path.GetRelativePath(directorioPermitido, rutaArchivo);

                    if (Path.IsPathRooted(rutaRelativa) ||
                        rutaRelativa == ".." ||
                        rutaRelativa.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                        rutaRelativa.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
                    {
                        throw new UnauthorizedAccessException(
                            "La ruta del respaldo está fuera del directorio autorizado.");
                    }

                    if (!string.Equals(Path.GetExtension(rutaArchivo), ".backup",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("El archivo no tiene una extensión de respaldo permitida.");
                    }

                    if (!File.Exists(rutaArchivo))
                        throw new FileNotFoundException("El archivo de respaldo no existe.", rutaArchivo);
                }

                // Comprobar que PostgreSQL puede leer el archivo antes de modificar la base.
                // La restauración es una operación crítica: no debe detenerse si el navegador
                // cierra la solicitud o se pierde la conexión HTTP.
                await ValidarRespaldoAsync(rutaArchivo, CancellationToken.None);

                // Si no se puede crear la copia preventiva, la restauración no continúa.
                await CrearRespaldoInternoAsync(
                    usuarioId,
                    "MANUAL",
                    CancellationToken.None,
                    "Respaldo preventivo generado automáticamente antes de una restauración.");

                relacionesDesactivadas = true;
                using (var connection = _dbConnection.CreateConnection())
                {
                    connection.Execute(
                        """
                        ALTER TABLE public.respaldo
                            DROP CONSTRAINT IF EXISTS fk_respaldo_usuario;
                        ALTER TABLE public.configuracion_respaldo
                            DROP CONSTRAINT IF EXISTS fk_config_usuario;
                        ALTER TABLE public.historial_restauracion
                            DROP CONSTRAINT IF EXISTS fk_historial_usuario;
                        """);
                }

                // Esta tabla puede no existir en respaldos antiguos. Se desactiva
                // únicamente su FK para permitir que pg_restore reconstruya usuario.
                DesactivarRelacionTokensRecuperacion();

                restauracionIniciada = true;

                var proceso = CrearProceso("pg_restore");
                proceso.ArgumentList.Add("--clean");
                proceso.ArgumentList.Add("--if-exists");
                proceso.ArgumentList.Add("--single-transaction");
                proceso.ArgumentList.Add("--exit-on-error");
                proceso.ArgumentList.Add("--no-owner");
                proceso.ArgumentList.Add("--no-privileges");
                proceso.ArgumentList.Add("--no-password");

                AgregarConexion(proceso);
                proceso.ArgumentList.Add(rutaArchivo);

                // No utilizar el CancellationToken de la solicitud HTTP en pg_restore.
                // El proceso tiene su propio límite configurable de duración.
                await EjecutarProcesoAsync(proceso, CancellationToken.None);

                // Los tokens pertenecen al estado anterior de los usuarios restaurados.
                // Se invalidan y se reconstruye su FK después de restaurar el esquema.
                RestaurarRelacionTokensRecuperacion(invalidarTokens: true);

                // Las tablas administrativas se excluyeron del respaldo.
                // Se limpian referencias a usuarios que ya no existan y se reponen sus FK.
                RestaurarRelacionesAdministrativas();
                relacionesDesactivadas = false;

                RegistrarHistorialRestauracion(
                    respaldoId,
                    rutaArchivo,
                    "EXITOSA",
                    "Restauración completada correctamente. Se generó un respaldo preventivo antes de la operación.",
                    usuarioId);

                _logger.LogInformation(
                    "Restauración del respaldo {BackupId} completada correctamente.",
                    respaldoId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error al restaurar el respaldo {BackupId}.",
                    respaldoId);

                if (relacionesDesactivadas)
                {
                    try
                    {
                        // Si pg_restore falla, su transacción revierte los cambios del esquema.
                        // Se repone la FK sin invalidar los tokens que existían antes del intento.
                        RestaurarRelacionTokensRecuperacion(invalidarTokens: false);
                        RestaurarRelacionesAdministrativas();
                    }
                    catch (Exception fkEx)
                    {
                        _logger.LogCritical(fkEx,
                            "No fue posible reponer las relaciones administrativas después de la restauración fallida.");
                    }
                }

                try
                {
                    RegistrarHistorialRestauracion(
                        respaldoId,
                        rutaArchivo,
                        "FALLIDA",
                        (restauracionIniciada
                            ? "La restauración no pudo completarse. "
                            : "La restauración no se ejecutó. ") + ex.Message,
                        usuarioId);
                }
                catch (Exception historyEx)
                {
                    _logger.LogError(historyEx,
                        "No fue posible registrar el fallo de restauración del respaldo {BackupId}.",
                        respaldoId);
                }

                throw new InvalidOperationException(
                    "No fue posible completar la restauración. Revisa el historial y los registros de la aplicación.",
                    ex);
            }
        }

        // Desactivar temporalmente la FK de los tokens de recuperación.
        // Esto permite restaurar copias antiguas que no contienen esta tabla.
        private void DesactivarRelacionTokensRecuperacion()
        {
            using var connection = _dbConnection.CreateConnection();

            connection.Execute(
                """
                DO $$
                BEGIN
                    IF to_regclass('public.password_reset_token') IS NOT NULL THEN
                        ALTER TABLE public.password_reset_token
                            DROP CONSTRAINT IF EXISTS password_reset_token_usuario_id_fkey;
                    END IF;
                END
                $$;
                """);
        }

        // Restablecer la FK de recuperación. Después de una restauración exitosa,
        // los tokens se invalidan porque pueden corresponder a usuarios anteriores.
        // Si la restauración falla, se conservan intactos.
        private void RestaurarRelacionTokensRecuperacion(bool invalidarTokens)
        {
            using var connection = _dbConnection.CreateConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                if (invalidarTokens)
                {
                    connection.Execute(
                        """
                        DO $$
                        BEGIN
                            IF to_regclass('public.password_reset_token') IS NOT NULL THEN
                                DELETE FROM public.password_reset_token;
                            END IF;
                        END
                        $$;
                        """,
                        transaction: transaction,
                        commandTimeout: 180);
                }

                connection.Execute(
                    """
                    DO $$
                    BEGIN
                        IF to_regclass('public.password_reset_token') IS NOT NULL
                           AND to_regclass('public.usuario') IS NOT NULL THEN
                            ALTER TABLE public.password_reset_token
                                DROP CONSTRAINT IF EXISTS password_reset_token_usuario_id_fkey;

                            ALTER TABLE public.password_reset_token
                                ADD CONSTRAINT password_reset_token_usuario_id_fkey
                                FOREIGN KEY (usuario_id)
                                REFERENCES public.usuario (id_usuario)
                                ON DELETE CASCADE;
                        END IF;
                    END
                    $$;
                    """,
                    transaction: transaction,
                    commandTimeout: 180);

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // Reponer las claves foráneas de las tablas administrativas.
        // Los usuarios que ya no existan se desvinculan para evitar referencias huérfanas.
        private void RestaurarRelacionesAdministrativas()
        {
            using var connection = _dbConnection.CreateConnection();

            // BeginTransaction requiere que la conexión esté abierta.
            // Dapper abre conexiones automáticamente para Execute/Query,
            // pero no lo hace antes de llamar directamente a BeginTransaction.
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                connection.Execute(
                    """
                    ALTER TABLE public.respaldo
                        DROP CONSTRAINT IF EXISTS fk_respaldo_usuario;
                    ALTER TABLE public.configuracion_respaldo
                        DROP CONSTRAINT IF EXISTS fk_config_usuario;
                    ALTER TABLE public.historial_restauracion
                        DROP CONSTRAINT IF EXISTS fk_historial_usuario;

                    UPDATE public.respaldo r
                    SET usuario_id = NULL
                    WHERE r.usuario_id IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM public.usuario u
                          WHERE u.id_usuario = r.usuario_id
                      );

                    UPDATE public.configuracion_respaldo c
                    SET usuario_actualizacion = NULL
                    WHERE c.usuario_actualizacion IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM public.usuario u
                          WHERE u.id_usuario = c.usuario_actualizacion
                      );

                    UPDATE public.historial_restauracion h
                    SET usuario_id = NULL
                    WHERE h.usuario_id IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM public.usuario u
                          WHERE u.id_usuario = h.usuario_id
                      );

                    ALTER TABLE public.respaldo
                        ADD CONSTRAINT fk_respaldo_usuario
                        FOREIGN KEY (usuario_id)
                        REFERENCES public.usuario (id_usuario)
                        ON UPDATE NO ACTION ON DELETE NO ACTION;

                    ALTER TABLE public.configuracion_respaldo
                        ADD CONSTRAINT fk_config_usuario
                        FOREIGN KEY (usuario_actualizacion)
                        REFERENCES public.usuario (id_usuario)
                        ON UPDATE NO ACTION ON DELETE NO ACTION;

                    ALTER TABLE public.historial_restauracion
                        ADD CONSTRAINT fk_historial_usuario
                        FOREIGN KEY (usuario_id)
                        REFERENCES public.usuario (id_usuario)
                        ON UPDATE NO ACTION ON DELETE NO ACTION;
                    """,
                    transaction: transaction,
                    commandTimeout: 180);

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // Registrar el resultado de la restauración en el historial administrativo.
        private void RegistrarHistorialRestauracion(
            int respaldoId,
            string rutaArchivo,
            string estado,
            string observaciones,
            int? usuarioId)
        {
            using var connection = _dbConnection.CreateConnection();

            connection.Execute(
                """
                INSERT INTO public.historial_restauracion
                    (respaldo_id, ruta_archivo, estado, observaciones, usuario_id)
                VALUES
                    (
                        @RespaldoId,
                        @RutaArchivo,
                        @Estado,
                        @Observaciones,
                        CASE
                            WHEN @UsuarioId IS NOT NULL
                             AND EXISTS (
                                 SELECT 1 FROM public.usuario
                                 WHERE id_usuario = @UsuarioId
                             )
                            THEN @UsuarioId
                            ELSE NULL
                        END
                    );
                """,
                new
                {
                    RespaldoId = respaldoId,
                    RutaArchivo = rutaArchivo,
                    Estado = estado,
                    Observaciones = observaciones,
                    UsuarioId = usuarioId
                });
        }

        // Validar el archivo generado utilizando pg_restore.
        private async Task ValidarRespaldoAsync(
            string rutaArchivo,
            CancellationToken cancellationToken)
        {
            var proceso = CrearProceso("pg_restore");

            proceso.ArgumentList.Add("--list");
            proceso.ArgumentList.Add("--no-password");
            proceso.ArgumentList.Add(rutaArchivo);

            await EjecutarProcesoAsync(proceso, cancellationToken);
        }

        // Registrar el resultado en PostgreSQL.
        private BackupRecord RegistrarRespaldo(
            int? usuarioId,
            string rutaArchivo,
            string estado,
            string observaciones,
            string tipo)
        {
            using var connection = _dbConnection.CreateConnection();

            int id = connection.ExecuteScalar<int>(
                """
                INSERT INTO respaldo
                    (fecha_hora, tipo, ruta_archivo,
                     estado, observaciones, usuario_id)
                VALUES
                    (@Fecha, @Tipo, @Ruta,
                     @Estado, @Observaciones, @UsuarioId)
                RETURNING id_respaldo;
                """,
                new
                {
                    Fecha = DateTime.Now,
                    Tipo = tipo,
                    Ruta = rutaArchivo,
                    Estado = estado,
                    Observaciones = observaciones,
                    UsuarioId = usuarioId
                });

            return new BackupRecord
            {
                IdRespaldo = id,
                FechaHora = DateTime.Now,
                Tipo = tipo,
                RutaArchivo = rutaArchivo,
                Estado = estado,
                Observaciones = observaciones,
                UsuarioId = usuarioId
            };
        }

        // Configurar el ejecutable de PostgreSQL.
        private ProcessStartInfo CrearProceso(string ejecutable)
        {
            string ruta = _configuration[
                $"BackupSettings:{(ejecutable == "pg_dump" ? "PgDumpPath" : "PgRestorePath")}"]
                ?? ejecutable;

            return new ProcessStartInfo
            {
                FileName = ruta,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
        }

        // Obtener las credenciales desde la conexión existente.
        private void AgregarConexion(ProcessStartInfo proceso)
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "No se encontró la cadena de conexión.");

            var builder =
                new NpgsqlConnectionStringBuilder(connectionString);

            proceso.ArgumentList.Add("--host");
            proceso.ArgumentList.Add(builder.Host);

            proceso.ArgumentList.Add("--port");
            proceso.ArgumentList.Add(builder.Port.ToString());

            proceso.ArgumentList.Add("--username");
            proceso.ArgumentList.Add(builder.Username);

            proceso.ArgumentList.Add("--dbname");
            proceso.ArgumentList.Add(builder.Database);

            // La contraseña no se expone en los argumentos del proceso.
            proceso.Environment["PGPASSWORD"] = builder.Password;

            string sslMode = builder.SslMode.ToString().ToLowerInvariant()
                .Replace("verifyca", "verify-ca")
                .Replace("verifyfull", "verify-full");

            proceso.Environment["PGSSLMODE"] = sslMode;
        }

        // Ejecutar procesos externos de forma asíncrona.
        // Las restauraciones utilizan un límite independiente de la solicitud HTTP.
        private async Task EjecutarProcesoAsync(
            ProcessStartInfo inicio,
            CancellationToken cancellationToken)
        {
            using var proceso = new Process
            {
                StartInfo = inicio
            };

            Task<string>? salidaTask = null;
            Task<string>? errorTask = null;

            try
            {
                if (!proceso.Start())
                    throw new InvalidOperationException(
                        "No se pudo iniciar el proceso de PostgreSQL.");

                // Leer ambas salidas desde el inicio para evitar bloqueos por buffers llenos.
                salidaTask = proceso.StandardOutput.ReadToEndAsync();
                errorTask = proceso.StandardError.ReadToEndAsync();

                bool esRestauracion =
                    string.Equals(inicio.FileName,
                        _configuration["BackupSettings:PgRestorePath"] ?? "pg_restore",
                        StringComparison.OrdinalIgnoreCase)
                    || inicio.ArgumentList.Any(a =>
                        string.Equals(a, "--single-transaction", StringComparison.Ordinal));

                int minutosConfigurados = esRestauracion
                    ? _configuration.GetValue<int?>("BackupSettings:RestoreTimeoutMinutes") ?? 120
                    : _configuration.GetValue<int?>("BackupSettings:ProcessTimeoutMinutes") ?? 30;

                if (minutosConfigurados < 1)
                    minutosConfigurados = esRestauracion ? 120 : 30;

                using var timeout =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

                timeout.CancelAfter(TimeSpan.FromMinutes(minutosConfigurados));

                try
                {
                    await proceso.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    // Finalizar el árbol de procesos y esperar su terminación real antes
                    // de intentar reconectar a PostgreSQL desde el servicio.
                    try
                    {
                        if (!proceso.HasExited)
                            proceso.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException)
                    {
                        // El proceso terminó entre la comprobación y Kill.
                    }

                    try
                    {
                        await proceso.WaitForExitAsync(CancellationToken.None);
                    }
                    catch (InvalidOperationException)
                    {
                        // El proceso ya no está disponible.
                    }

                    string salidaCancelada = salidaTask is not null
                        ? await salidaTask
                        : string.Empty;

                    string errorCancelado = errorTask is not null
                        ? await errorTask
                        : string.Empty;

                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(
                            "La operación de PostgreSQL fue cancelada explícitamente.",
                            null,
                            cancellationToken);
                    }

                    throw new TimeoutException(
                        $"El proceso {Path.GetFileName(inicio.FileName)} superó el límite de " +
                        $"{minutosConfigurados} minutos. " +
                        (string.IsNullOrWhiteSpace(errorCancelado)
                            ? salidaCancelada
                            : errorCancelado));
                }

                string salida = salidaTask is not null
                    ? await salidaTask
                    : string.Empty;

                string error = errorTask is not null
                    ? await errorTask
                    : string.Empty;

                if (proceso.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        $"El proceso {Path.GetFileName(inicio.FileName)} terminó con código " +
                        $"{proceso.ExitCode}. " +
                        (string.IsNullOrWhiteSpace(error) ? salida : error));
                }

                _logger.LogInformation(
                    "El proceso PostgreSQL {Executable} finalizó correctamente.",
                    Path.GetFileName(inicio.FileName));
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new InvalidOperationException(
                    $"No se encontró {inicio.FileName}. " +
                    "Verifica la instalación de PostgreSQL.",
                    ex);
            }
        }

        // Directorio privado para los respaldos.
        private string ObtenerDirectorioRespaldos()
        {
            string configurado =
                _configuration["BackupSettings:Directory"]
                ?? "App_Data/Backups";

            string directorio = Path.GetFullPath(
                Path.IsPathRooted(configurado)
                    ? configurado
                    : Path.Combine(
                        _environment.ContentRootPath,
                        configurado));

            string webRoot = Path.GetFullPath(
                _environment.WebRootPath
                ?? Path.Combine(_environment.ContentRootPath, "wwwroot"));

            if (directorio.StartsWith(
                webRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    directorio,
                    webRoot,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Los respaldos no pueden almacenarse dentro de wwwroot.");
            }

            return directorio;
        }
    }

    /// <summary>
    /// Indica que ya existe una operación de respaldo, restauración o retención en curso.
    /// </summary>
    public sealed class BackupOperationInProgressException : InvalidOperationException
    {
        public BackupOperationInProgressException()
            : base("Ya existe una operación de respaldo o restauración en curso. Inténtelo nuevamente cuando finalice.")
        {
        }
    }
}
