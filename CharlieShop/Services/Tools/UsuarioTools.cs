
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class UsuarioTools
    {
        private readonly DbConnection _dbConnection;

        public UsuarioTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        // =====================================================
        // CONSULTAR USUARIOS
        // =====================================================

        public async Task<IEnumerable<object>> ConsultarUsuariosAsync(
            string? busqueda = null,
            bool? estado = null,
            int? idRol = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    u.nombre AS Nombre,
                    u.usuario AS NombreUsuario,
                    u.email AS Correo,
                    r.nombre AS Rol,
                    CASE
                        WHEN u.estado = TRUE THEN 'Activo'
                        ELSE 'Inactivo'
                    END AS Estado
                FROM usuario u
                LEFT JOIN rol r
                    ON r.id_rol = u.rol_id
                WHERE
                    (
                        @Busqueda IS NULL
                        OR CAST(u.id_usuario AS TEXT) = @Busqueda
                        OR u.nombre ILIKE '%' || @Busqueda || '%'
                        OR u.usuario ILIKE '%' || @Busqueda || '%'
                        OR u.email ILIKE '%' || @Busqueda || '%'
                        OR r.nombre ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @Estado IS NULL
                        OR u.estado = @Estado
                    )
                    AND (
                        @IdRol IS NULL
                        OR u.rol_id = @IdRol
                    )
                ORDER BY u.nombre;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = Normalizar(busqueda),
                Estado = estado,
                IdRol = idRol
            });

            return resultado.Select(x => (object)x);
        }

        // =====================================================
        // CONSULTAR USUARIO POR ID
        // =====================================================

        public async Task<object?> ObtenerUsuarioPorIdAsync(int idUsuario)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    u.id_usuario AS IdUsuario,
                    u.nombre AS Nombre,
                    u.usuario AS NombreUsuario,
                    u.email AS Correo,
                    r.nombre AS Rol,
                    CASE
                        WHEN u.estado = TRUE THEN 'Activo'
                        ELSE 'Inactivo'
                    END AS Estado
                FROM usuario u
                LEFT JOIN rol r
                    ON r.id_rol = u.rol_id
                WHERE u.id_usuario = @IdUsuario;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdUsuario = idUsuario }
            );
        }

        // =====================================================
        // CONSULTAR USUARIO POR NOMBRE, USUARIO O CORREO
        // =====================================================

        public async Task<object?> ObtenerUsuarioPorNombreAsync(
            string nombreUsuario)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    u.id_usuario AS IdUsuario,
                    u.nombre AS Nombre,
                    u.usuario AS NombreUsuario,
                    u.email AS Correo,
                    r.nombre AS Rol,
                    CASE
                        WHEN u.estado = TRUE THEN 'Activo'
                        ELSE 'Inactivo'
                    END AS Estado
                FROM usuario u
                LEFT JOIN rol r
                    ON r.id_rol = u.rol_id
                WHERE
                    u.usuario ILIKE '%' || @Busqueda || '%'
                    OR u.nombre ILIKE '%' || @Busqueda || '%'
                    OR u.email ILIKE '%' || @Busqueda || '%'
                ORDER BY
                    CASE
                        WHEN u.usuario ILIKE @Busqueda THEN 1
                        WHEN u.nombre ILIKE @Busqueda THEN 2
                        ELSE 3
                    END,
                    u.nombre
                LIMIT 10;
                """;

            var resultados = (await connection.QueryAsync(
                sql,
                new { Busqueda = nombreUsuario.Trim() }
            )).ToList();

            if (resultados.Count == 1)
                return resultados[0];

            return resultados.Select(x => (object)x);
        }

        // =====================================================
        // CONSULTAR ROLES
        // =====================================================

        public async Task<IEnumerable<object>> ConsultarRolesAsync(
            string? busqueda = null,
            bool? estado = null)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    r.id_rol AS IdRol,
                    r.nombre AS Nombre,
                    r.descripcion AS Descripcion,
                    CASE
                        WHEN r.estado = TRUE THEN 'Activo'
                        ELSE 'Inactivo'
                    END AS Estado,
                    (
                        SELECT COUNT(*)
                        FROM usuario u
                        WHERE u.rol_id = r.id_rol
                    ) AS CantidadUsuarios
                FROM rol r
                WHERE
                    (
                        @Busqueda IS NULL
                        OR r.nombre ILIKE '%' || @Busqueda || '%'
                        OR r.descripcion ILIKE '%' || @Busqueda || '%'
                    )
                    AND (
                        @Estado IS NULL
                        OR r.estado = @Estado
                    )
                ORDER BY r.nombre;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                Busqueda = Normalizar(busqueda),
                Estado = estado
            });

            return resultado.Select(x => (object)x);
        }

        // =====================================================
        // CONSULTAR ROL POR ID
        // =====================================================

        public async Task<object?> ObtenerRolPorIdAsync(int idRol)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    r.id_rol AS IdRol,
                    r.nombre AS Nombre,
                    r.descripcion AS Descripcion,
                    CASE
                        WHEN r.estado = TRUE THEN 'Activo'
                        ELSE 'Inactivo'
                    END AS Estado,
                    (
                        SELECT COUNT(*)
                        FROM usuario u
                        WHERE u.rol_id = r.id_rol
                    ) AS CantidadUsuarios
                FROM rol r
                WHERE r.id_rol = @IdRol;
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new { IdRol = idRol }
            );
        }

        // =====================================================
        // RESUMEN DE USUARIOS
        // =====================================================

        public async Task<object> ConsultarResumenUsuariosAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    COUNT(*) AS TotalUsuarios,
                    COUNT(*) FILTER (
                        WHERE estado = TRUE
                    ) AS UsuariosActivos,
                    COUNT(*) FILTER (
                        WHERE estado = FALSE
                    ) AS UsuariosInactivos
                FROM usuario;
                """;

            return await connection.QueryFirstAsync(sql);
        }

        // =====================================================
        // CONSULTAR USUARIOS POR ROL
        // =====================================================

        public async Task<IEnumerable<object>> ConsultarUsuariosPorRolAsync(
            int idRol)
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                SELECT
                    u.nombre AS Nombre,
                    u.usuario AS NombreUsuario,
                    u.email AS Correo,
                    CASE
                        WHEN u.estado = TRUE THEN 'Activo'
                        ELSE 'Inactivo'
                    END AS Estado
                FROM usuario u
                WHERE u.rol_id = @IdRol
                ORDER BY u.nombre;
                """;

            var resultado = await connection.QueryAsync(sql, new
            {
                IdRol = idRol
            });

            return resultado.Select(x => (object)x);
        }

        // =====================================================
        // NORMALIZAR BÚSQUEDA
        // =====================================================

        private static string? Normalizar(string? valor)
        {
            return string.IsNullOrWhiteSpace(valor)
                ? null
                : valor.Trim();
        }
    }
}
