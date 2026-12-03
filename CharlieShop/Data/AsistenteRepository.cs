
using CharlieShop.Models;
using Dapper;

namespace CharlieShop.Data
{
    public class AsistenteRepository
    {
        private readonly DbConnection _dbConnection;

        public AsistenteRepository(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<int> CrearConversacionAsync(
            int usuarioId,
            string titulo)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                INSERT INTO conversacion (usuario_id, titulo)
                VALUES (@UsuarioId, @Titulo)
                RETURNING id_conversacion;
                """;

            return await connection.QuerySingleAsync<int>(sql, new
            {
                UsuarioId = usuarioId,
                Titulo = titulo
            });
        }

        public async Task<int> GuardarMensajeAsync(Mensaje mensaje)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                WITH nuevo_mensaje AS (
                    INSERT INTO mensaje (
                        conversacion_id,
                        rol,
                        contenido,
                        estado_lectura,
                        fecha_lectura,
                        estado_procesamiento
                    )
                    VALUES (
                        @ConversacionId,
                        @Rol,
                        @Contenido,
                        @EstadoLectura,
                        @FechaLectura,
                        @EstadoProcesamiento
                    )
                    RETURNING id_mensaje, conversacion_id
                ),
                actualizar_conversacion AS (
                    UPDATE conversacion c
                    SET fecha_actualizacion = CURRENT_TIMESTAMP
                    FROM nuevo_mensaje nm
                    WHERE c.id_conversacion = nm.conversacion_id
                    RETURNING c.id_conversacion
                )
                SELECT nm.id_mensaje
                FROM nuevo_mensaje nm
                INNER JOIN actualizar_conversacion ac
                    ON ac.id_conversacion = nm.conversacion_id;
                """;

            return await connection.QuerySingleAsync<int>(sql, mensaje);
        }

        public async Task ActualizarEstadoMensajeAsync(
            int mensajeId,
            string estado)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                UPDATE mensaje
                SET estado_procesamiento = @Estado
                WHERE id_mensaje = @MensajeId;
                """;

            await connection.ExecuteAsync(sql, new
            {
                MensajeId = mensajeId,
                Estado = estado
            });
        }

        public async Task<IEnumerable<Mensaje>> ObtenerHistorialAsync(
            int conversacionId,
            int usuarioId)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    m.id_mensaje AS IdMensaje,
                    m.conversacion_id AS ConversacionId,
                    m.rol AS Rol,
                    m.contenido AS Contenido,
                    m.fecha_creacion AS FechaCreacion,
                    m.estado_lectura AS EstadoLectura,
                    m.fecha_lectura AS FechaLectura,
                    m.estado_procesamiento AS EstadoProcesamiento
                FROM mensaje m
                INNER JOIN conversacion c
                    ON c.id_conversacion = m.conversacion_id
                WHERE m.conversacion_id = @ConversacionId
                  AND c.usuario_id = @UsuarioId
                ORDER BY m.fecha_creacion, m.id_mensaje;
                """;

            return await connection.QueryAsync<Mensaje>(sql, new
            {
                ConversacionId = conversacionId,
                UsuarioId = usuarioId
            });
        }

        public async Task<bool> ConversacionPerteneceAUsuarioAsync(
            int conversacionId,
            int usuarioId)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT EXISTS (
                    SELECT 1
                    FROM conversacion
                    WHERE id_conversacion = @ConversacionId
                      AND usuario_id = @UsuarioId
                );
                """;

            return await connection.QuerySingleAsync<bool>(sql, new
            {
                ConversacionId = conversacionId,
                UsuarioId = usuarioId
            });
        }

        public async Task<IEnumerable<Conversacion>> ObtenerConversacionesAsync(
            int usuarioId)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    id_conversacion AS IdConversacion,
                    usuario_id AS UsuarioId,
                    titulo AS Titulo,
                    fecha_creacion AS FechaCreacion,
                    fecha_actualizacion AS FechaActualizacion,
                    activa AS Activa
                FROM conversacion
                WHERE usuario_id = @UsuarioId
                  AND activa = TRUE
                ORDER BY fecha_actualizacion DESC;
                """;

            return await connection.QueryAsync<Conversacion>(
                sql,
                new { UsuarioId = usuarioId }
            );
        }

        public async Task<bool> EliminarConversacionAsync(
            int conversacionId,
            int usuarioId)
        {
            using var connection = _dbConnection.CreateConnection();
            connection.Open();

            using var transaction = connection.BeginTransaction();

            const string verificarSql = """
                SELECT id_conversacion
                FROM conversacion
                WHERE id_conversacion = @ConversacionId
                  AND usuario_id = @UsuarioId
                FOR UPDATE;
                """;

            int? idEncontrado = await connection.QuerySingleOrDefaultAsync<int?>(
                verificarSql,
                new
                {
                    ConversacionId = conversacionId,
                    UsuarioId = usuarioId
                },
                transaction
            );

            if (!idEncontrado.HasValue)
            {
                transaction.Rollback();
                return false;
            }

            const string eliminarMensajesSql = """
                DELETE FROM mensaje
                WHERE conversacion_id = @ConversacionId;
                """;

            await connection.ExecuteAsync(
                eliminarMensajesSql,
                new { ConversacionId = conversacionId },
                transaction
            );

            const string eliminarConversacionSql = """
                DELETE FROM conversacion
                WHERE id_conversacion = @ConversacionId
                  AND usuario_id = @UsuarioId;
                """;

            int filasEliminadas = await connection.ExecuteAsync(
                eliminarConversacionSql,
                new
                {
                    ConversacionId = conversacionId,
                    UsuarioId = usuarioId
                },
                transaction
            );

            transaction.Commit();
            return filasEliminadas == 1;
        }

        public async Task<int> ObtenerConversacionIdPorMensajeAsync(int mensajeId)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT conversacion_id
                FROM mensaje
                WHERE id_mensaje = @MensajeId;
                """;

            return await connection.QuerySingleAsync<int>(
                sql,
                new { MensajeId = mensajeId }
            );
        }
    }
}
