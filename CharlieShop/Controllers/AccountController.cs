using CharlieShop.Data;
using CharlieShop.Models;
using CharlieShop.Services;
using Dapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.RateLimiting;

namespace CharlieShop.Controllers
{
    public class AccountController : Controller
    {
        private readonly DbConnection _dbConnection;
        private readonly PasswordHasher<Usuario> _passwordHasher;
        private readonly EmailService _emailService;

        public AccountController(
            DbConnection dbConnection,
            EmailService emailService)
        {
            _dbConnection = dbConnection;
            _emailService = emailService;
            _passwordHasher = new PasswordHasher<Usuario>();
        }

        // =====================================================
        // FORGOT PASSWORD - GET
        // =====================================================

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View("~/Views/Home/ForgotPassword.cshtml");
        }

        // =====================================================
        // FORGOT PASSWORD - POST
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel modelo)
        {
            if (!ModelState.IsValid)
                return View("~/Views/Home/ForgotPassword.cshtml", modelo);

            try
            {
                modelo.Email = modelo.Email.Trim().ToLowerInvariant();
                using var connection = _dbConnection.CreateConnection();

                var parametros = new DynamicParameters();
                parametros.Add("p_email", modelo.Email, DbType.String, ParameterDirection.Input);
                parametros.Add("o_id_usuario", dbType: DbType.Int32, direction: ParameterDirection.Output);
                parametros.Add("o_nombre", dbType: DbType.String, direction: ParameterDirection.Output);
                parametros.Add("o_usuario", dbType: DbType.String, direction: ParameterDirection.Output);
                parametros.Add("o_contrasena_hash", dbType: DbType.String, direction: ParameterDirection.Output);
                parametros.Add("o_email", dbType: DbType.String, direction: ParameterDirection.Output);
                parametros.Add("o_rol_id", dbType: DbType.Int32, direction: ParameterDirection.Output);
                parametros.Add("o_estado", dbType: DbType.Boolean, direction: ParameterDirection.Output);
                parametros.Add("o_fecha_creacion", dbType: DbType.DateTime, direction: ParameterDirection.Output);

                connection.Execute("sp_obtener_usuario_por_email", parametros,
                    commandType: CommandType.StoredProcedure);

                int? idUsuario = parametros.Get<int?>("o_id_usuario");
                string? emailUsuario = parametros.Get<string?>("o_email");
                string nombreUsuario = parametros.Get<string?>("o_nombre") ??
                    parametros.Get<string?>("o_usuario") ?? "usuario";

                // Respuesta idéntica exista o no la cuenta.
                if (idUsuario.HasValue && !string.IsNullOrWhiteSpace(emailUsuario))
                {
                    byte[] tokenBytes = RandomNumberGenerator.GetBytes(32);
                    string token = WebEncoders.Base64UrlEncode(tokenBytes);
                    string tokenHash = Convert.ToHexString(SHA256.HashData(
                        Encoding.UTF8.GetBytes(token)));
                    DateTime expiracion = DateTime.UtcNow.AddMinutes(30);

                    connection.Execute(@"
                        UPDATE password_reset_token
                        SET used_at = CURRENT_TIMESTAMP
                        WHERE usuario_id = @UsuarioId AND used_at IS NULL;",
                        new { UsuarioId = idUsuario.Value });

                    const string guardarToken = @"
                        INSERT INTO password_reset_token
                            (usuario_id, token_hash, expires_at, created_at)
                        VALUES (@UsuarioId, @TokenHash, @ExpiresAt, CURRENT_TIMESTAMP);";
                    connection.Execute(guardarToken, new
                    {
                        UsuarioId = idUsuario.Value,
                        TokenHash = tokenHash,
                        ExpiresAt = expiracion
                    });

                    string enlace = Url.Action("ResetPassword", "Account",
                        new { token, email = emailUsuario }, Request.Scheme)!;
                    string cuerpo = $"""
                        <html><body style="font-family:Arial,sans-serif;color:#333">
                        <h2>Charlie Shop</h2>
                        <p>Hola <strong>{System.Net.WebUtility.HtmlEncode(nombreUsuario)}</strong>,</p>
                        <p>Recibimos una solicitud para restablecer tu contraseña.</p>
                        <p><a href="{System.Net.WebUtility.HtmlEncode(enlace)}">Restablecer contraseña</a></p>
                        <p>Este enlace vence en 30 minutos y solo puede utilizarse una vez.</p>
                        <p>Si no solicitaste este cambio, ignora este mensaje.</p>
                        </body></html>
                        """;

                    await _emailService.SendAsync(emailUsuario, "Charlie Shop - Recuperación de contraseña", cuerpo);
                }

                TempData["Mensaje"] = "Si el correo corresponde a una cuenta activa, recibirás instrucciones para recuperar tu contraseña.";
                return RedirectToAction(nameof(ForgotPassword));
            }
            catch (Exception ex)
            {
                // Diagnóstico temporal: registra el detalle en Output > Debug de Visual Studio.
                System.Diagnostics.Debug.WriteLine(
                    $"Error en ForgotPassword: {ex}");

                ModelState.AddModelError("", "No fue posible procesar la solicitud. Intente nuevamente.");
                return View("~/Views/Home/ForgotPassword.cshtml", modelo);
            }
        }

        // =====================================================
        // RESET PASSWORD - GET / POST
        // =====================================================

        [HttpGet]
        public IActionResult ResetPassword(string token, string email)
        {
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(email))
                return BadRequest();

            return View("~/Views/Home/ResetPassword.cshtml",
                new ResetPasswordViewModel { Token = token, Email = email });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel modelo)
        {
            if (!ModelState.IsValid)
                return View("~/Views/Home/ResetPassword.cshtml", modelo);

            try
            {
                using var connection = _dbConnection.CreateConnection();
                using var transaction = connection.BeginTransaction();

                string tokenHash = Convert.ToHexString(SHA256.HashData(
                    Encoding.UTF8.GetBytes(modelo.Token)));

                var reset = connection.QuerySingleOrDefault<ResetTokenUsuario>(@"
                    SELECT t.id, t.usuario_id AS UsuarioId, u.nombre AS Nombre,
                           u.usuario AS UsuarioNombre, u.contrasena_hash AS ContrasenaHash,
                           u.email AS Email, u.rol_id AS RolId, u.estado AS Estado,
                           u.fecha_creacion AS FechaCreacion
                    FROM password_reset_token t
                    INNER JOIN usuario u ON u.id_usuario = t.usuario_id
                    WHERE t.token_hash = @TokenHash
                      AND LOWER(u.email) = LOWER(@Email)
                      AND t.used_at IS NULL
                      AND t.expires_at > CURRENT_TIMESTAMP
                      AND u.estado = TRUE
                    FOR UPDATE OF t",
                    new { TokenHash = tokenHash, Email = modelo.Email }, transaction);

                if (reset == null)
                {
                    transaction.Rollback();
                    ModelState.AddModelError("", "El enlace no es válido o ha vencido. Solicita uno nuevo.");
                    return View("~/Views/Home/ResetPassword.cshtml", modelo);
                }

                var usuario = new Usuario
                {
                    IdUsuario = reset.UsuarioId,
                    Nombre = reset.Nombre ?? string.Empty,
                    UsuarioNombre = reset.UsuarioNombre ?? string.Empty,
                    ContrasenaHash = reset.ContrasenaHash ?? string.Empty,
                    Email = reset.Email,
                    RolId = reset.RolId,
                    Estado = reset.Estado,
                    FechaCreacion = reset.FechaCreacion
                };

                string hash = _passwordHasher.HashPassword(usuario, modelo.Contrasena);
                connection.Execute("UPDATE usuario SET contrasena_hash = @Hash WHERE id_usuario = @Id",
                    new { Hash = hash, Id = reset.UsuarioId }, transaction);
                connection.Execute("UPDATE password_reset_token SET used_at = CURRENT_TIMESTAMP WHERE id = @Id",
                    new { reset.Id }, transaction);
                connection.Execute("UPDATE password_reset_token SET used_at = CURRENT_TIMESTAMP WHERE usuario_id = @Id AND used_at IS NULL",
                    new { Id = reset.UsuarioId }, transaction);

                transaction.Commit();
                TempData["Mensaje"] = "Tu contraseña fue actualizada. Ya puedes iniciar sesión.";
                return RedirectToAction(nameof(Login));
            }
            catch (Exception)
            {
                ModelState.AddModelError("", "No fue posible restablecer la contraseña. Intenta nuevamente.");
                return View("~/Views/Home/ResetPassword.cshtml", modelo);
            }
        }

        private sealed class ResetTokenUsuario
        {
            public long Id { get; set; }
            public int UsuarioId { get; set; }
            public string? Nombre { get; set; }
            public string? UsuarioNombre { get; set; }
            public string? ContrasenaHash { get; set; }
            public string? Email { get; set; }
            public int RolId { get; set; }
            public bool Estado { get; set; }
            public DateTime FechaCreacion { get; set; }
        }

        // =====================================================
        // LOGIN - GET
        // =====================================================

        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction(
                    "HomePage",
                    "Home");
            }

            return View(
                "~/Views/Home/Index.cshtml");
        }

        // =====================================================
        // LOGIN - POST
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Login(
            LoginViewModel modelo)
        {
            if (!ModelState.IsValid)
            {
                return View(
                    "~/Views/Home/Index.cshtml",
                    modelo);
            }

            modelo.Usuario =
                modelo.Usuario.Trim();

            try
            {
                using var connection =
                    _dbConnection.CreateConnection();

                var parametros = new DynamicParameters();

                parametros.Add(
                    "p_usuario",
                    modelo.Usuario,
                    DbType.String,
                    ParameterDirection.Input);

                parametros.Add(
                    "o_id_usuario",
                    dbType: DbType.Int32,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_nombre",
                    dbType: DbType.String,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_usuario_nombre",
                    dbType: DbType.String,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_contrasena_hash",
                    dbType: DbType.String,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_email",
                    dbType: DbType.String,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_rol_id",
                    dbType: DbType.Int32,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_estado",
                    dbType: DbType.Boolean,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_fecha_creacion",
                    dbType: DbType.DateTime,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_nombre_rol",
                    dbType: DbType.String,
                    direction: ParameterDirection.Output);

                connection.Execute(
                    "sp_obtener_usuario_login",
                    parametros,
                    commandType: CommandType.StoredProcedure);

                int? idUsuario =
                    parametros.Get<int?>("o_id_usuario");

                if (!idUsuario.HasValue)
                {
                    ModelState.AddModelError(
                        "",
                        "El usuario o la contraseña son incorrectos.");

                    return View(
                        "~/Views/Home/Index.cshtml",
                        modelo);
                }

                var usuario = new UsuarioLogin
                {
                    IdUsuario = idUsuario.Value,
                    Nombre = parametros.Get<string?>("o_nombre") ?? string.Empty,
                    UsuarioNombre = parametros.Get<string?>("o_usuario_nombre") ?? string.Empty,
                    ContrasenaHash = parametros.Get<string?>("o_contrasena_hash") ?? string.Empty,
                    Email = parametros.Get<string?>("o_email"),
                    RolId = parametros.Get<int?>("o_rol_id") ?? 0,
                    Estado = parametros.Get<bool?>("o_estado") ?? false,
                    FechaCreacion = parametros.Get<DateTime?>("o_fecha_creacion") ?? DateTime.MinValue,
                    NombreRol = parametros.Get<string?>("o_nombre_rol") ?? string.Empty
                };

                if (!usuario.Estado)
                {
                    ModelState.AddModelError(
                        "",
                        "Esta cuenta se encuentra desactivada.");

                    return View(
                        "~/Views/Home/Index.cshtml",
                        modelo);
                }

                var usuarioParaHash = new Usuario
                {
                    IdUsuario = usuario.IdUsuario,
                    Nombre = usuario.Nombre,
                    UsuarioNombre = usuario.UsuarioNombre,
                    ContrasenaHash = usuario.ContrasenaHash,
                    Email = usuario.Email,
                    RolId = usuario.RolId,
                    Estado = usuario.Estado,
                    FechaCreacion = usuario.FechaCreacion
                };

                var resultado =
                    _passwordHasher.VerifyHashedPassword(
                        usuarioParaHash,
                        usuario.ContrasenaHash,
                        modelo.Contrasena);

                if (resultado ==
                    PasswordVerificationResult.Failed)
                {
                    ModelState.AddModelError(
                        "",
                        "El usuario o la contraseña son incorrectos.");

                    return View(
                        "~/Views/Home/Index.cshtml",
                        modelo);
                }

                var claims = new List<Claim>
                {
                    new Claim(
                        ClaimTypes.NameIdentifier,
                        usuario.IdUsuario.ToString()),

                    new Claim(
                        ClaimTypes.Name,
                        usuario.UsuarioNombre),

                    new Claim(
                        "NombreCompleto",
                        usuario.Nombre),

                    new Claim(
                        ClaimTypes.Role,
                        usuario.NombreRol.Trim().ToUpperInvariant())
                };

                if (!string.IsNullOrWhiteSpace(usuario.Email))
                {
                    claims.Add(
                        new Claim(
                            ClaimTypes.Email,
                            usuario.Email));
                }

                var identity =
                    new ClaimsIdentity(
                        claims,
                        CookieAuthenticationDefaults.AuthenticationScheme);

                var principal =
                    new ClaimsPrincipal(identity);

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    principal,
                    new AuthenticationProperties
                    {
                        IsPersistent = false,
                        AllowRefresh = true
                    });

                return RedirectToAction(
                    "HomePage",
                    "Home");
            }
            catch (PostgresException)
            {
                ModelState.AddModelError(
                    "",
                    "No fue posible procesar la solicitud. Intente nuevamente.");

                return View(
                    "~/Views/Home/Index.cshtml",
                    modelo);
            }
            catch (NpgsqlException)
            {
                ModelState.AddModelError(
                    "",
                    "No fue posible conectar con la base de datos. Intente nuevamente.");

                return View(
                    "~/Views/Home/Index.cshtml",
                    modelo);
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    "",
                    "No fue posible iniciar sesión. Intente nuevamente.");

                return View(
                    "~/Views/Home/Index.cshtml",
                    modelo);
            }
        }

        // =====================================================
        // LOGOUT
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);

            return RedirectToAction(
                "Login",
                "Account");
        }

        // =====================================================
        // ACCESS DENIED
        // =====================================================
        [HttpGet]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;

            return View("~/Views/Shared/AccessDenied.cshtml");
        }

    }

    // =========================================================
    // MODELO INTERNO PARA EL LOGIN
    // =========================================================

    public class UsuarioLogin
    {
        public int IdUsuario { get; set; }

        public string Nombre { get; set; } = string.Empty;

        public string UsuarioNombre { get; set; } = string.Empty;

        public string ContrasenaHash { get; set; } = string.Empty;

        public string? Email { get; set; }

        public int RolId { get; set; }

        public bool Estado { get; set; }

        public DateTime FechaCreacion { get; set; }

        public string NombreRol { get; set; } = string.Empty;
    }
}
