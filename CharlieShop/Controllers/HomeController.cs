using System.Data;
using System.Diagnostics;
using System.Text.Json;
using CharlieShop.Data;
using CharlieShop.Models;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace CharlieShop.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly DbConnection _dbConnection;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public HomeController(ILogger<HomeController> logger, DbConnection dbConnection)
        {
            _logger = logger;
            _dbConnection = dbConnection;
        }

        // =====================================================
        // INICIO
        // =====================================================
        [Authorize]
        [HttpGet]
        public IActionResult HomePage()
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                var usuarioIdClaim = User.FindFirst(
    System.Security.Claims.ClaimTypes.NameIdentifier
)?.Value;

                if (!int.TryParse(usuarioIdClaim, out int usuarioId))
                {
                    return Unauthorized();
                }

                bool esAdministrador = User.IsInRole("ADMINISTRADOR");

                var resultado = connection.QuerySingle<string>(
                    @"CALL sp_obtener_dashboard(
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

                var model = string.IsNullOrWhiteSpace(resultado)
                    ? new DashboardViewModel()
                    : JsonSerializer.Deserialize<DashboardViewModel>(resultado, _jsonOptions)
                        ?? new DashboardViewModel();

                ViewBag.VentasHoy = model.VentasHoy.ToString("C", new System.Globalization.CultureInfo("es-CR"));
                // Clientes registrados durante el día actual, consultados mediante SP.
                ViewBag.ClientesNuevos = connection.QuerySingle<int>(
                    "CALL sp_obtener_clientes_nuevos_hoy(NULL)",
                    commandType: CommandType.Text
                );

                if (User.IsInRole("ADMINISTRADOR"))
                {
                    ViewBag.ProductosStockBajo = model.ProductosStockBajo;
                    // El procedimiento expone cuentas pendientes, no confirma que estén vencidas.
                    ViewBag.CuentasVencidas = model.CuentasPendientes;
                }

                ViewBag.ActividadReciente = model.VentasRecientes
                    .OrderByDescending(v => v.Fecha)
                    .Take(5)
                    .Select(v => new
                    {
                        Titulo = $"Venta #VEN{v.IdVenta:D6}",
                        Descripcion = $"{v.Cliente} · {v.TotalNeto.ToString("C", new System.Globalization.CultureInfo("es-CR"))}",
                        Fecha = v.Fecha.ToString("dd/MM/yyyy HH:mm")
                    })
                    .ToList();

                return View(model);
            }
            catch (PostgresException ex)
            {
                _logger.LogError(ex, "Error al cargar los datos del HomePage.");
                TempData["Error"] = "No fue posible cargar la información de inicio. Verifique el procedimiento almacenado sp_obtener_dashboard.";
                return View(new DashboardViewModel());
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Error de conexión al cargar el HomePage.");
                TempData["Error"] = "No fue posible conectar con la base de datos.";
                return View(new DashboardViewModel());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al cargar el HomePage.");
                TempData["Error"] = "Ocurrió un error inesperado al cargar el inicio.";
                return View(new DashboardViewModel());
            }
        }

        // =====================================================
        // DASHBOARD
        // =====================================================

        [Authorize(Roles = "ADMINISTRADOR")]
        public IActionResult Dashboard()
        {
            return View();
        }


        // =====================================================
        // INDEX
        // =====================================================
        public IActionResult Index()
        {
            return View();
        }

        // =====================================================
        // PRIVACY
        // =====================================================
        public IActionResult Privacy()
        {
            return View();
        }

        // =====================================================
        // ERROR
        // =====================================================

        [AllowAnonymous]
        [ResponseCache(
            Duration = 0,
            Location = ResponseCacheLocation.None,
            NoStore = true)]
        public IActionResult Error()
        {
            Response.StatusCode = StatusCodes.Status500InternalServerError;

            return View(
                "~/Views/Shared/Error.cshtml",
                new ErrorViewModel
                {
                    RequestId = Activity.Current?.Id
                        ?? HttpContext.TraceIdentifier
                });
        }



        [AllowAnonymous]
        [HttpGet]
        public IActionResult NotFound()
        {
            Response.StatusCode = StatusCodes.Status404NotFound;

            return View("~/Views/Shared/NotFound.cshtml");
        }
    }
}
