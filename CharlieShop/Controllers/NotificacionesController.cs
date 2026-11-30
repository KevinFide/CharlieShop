
using System;
using System.Data;
using System.Threading.Tasks;
using CharlieShop.Data;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CharlieShop.Controllers
{
    [Authorize]
    public class NotificacionesController : Controller
    {
        private readonly DbConnection _dbConnection;

        public NotificacionesController(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        // =====================================================
        // OBTENER NOTIFICACIONES
        // =====================================================

        [HttpGet]
        public async Task<IActionResult> Obtener()
        {
            try
            {
                using var connection = _dbConnection.CreateConnection();

                // Sincronizar alertas de inventario
                await connection.ExecuteAsync(
                    "sp_sincronizar_notificaciones_stock",
                    commandType: CommandType.StoredProcedure);

                // Obtener notificaciones
                var parametros = new DynamicParameters();

                parametros.Add(
                    "o_notificaciones",
                    dbType: DbType.String,
                    direction: ParameterDirection.Output);

                parametros.Add(
                    "o_no_leidas",
                    dbType: DbType.Int32,
                    direction: ParameterDirection.Output);

                await connection.ExecuteAsync(
                    "sp_obtener_notificaciones",
                    parametros,
                    commandType: CommandType.StoredProcedure);

                return Json(new
                {
                    notificaciones = parametros.Get<string?>("o_notificaciones"),
                    noLeidas = parametros.Get<int>("o_no_leidas")
                });
            }
            catch (Exception)
            {
                return StatusCode(500, new
                {
                    mensaje = "No fue posible cargar las notificaciones."
                });
            }
        }

        // =====================================================
        // MARCAR NOTIFICACIÓN COMO LEÍDA
        // =====================================================

        [HttpPost]
        public async Task<IActionResult> MarcarLeida(int id)
        {
            if (id <= 0)
            {
                return BadRequest();
            }

            try
            {
                using var connection = _dbConnection.CreateConnection();

                var parametros = new DynamicParameters();

                parametros.Add(
                    "p_id_notificacion",
                    id,
                    DbType.Int32);

                await connection.ExecuteAsync(
                    "sp_marcar_notificacion_leida",
                    parametros,
                    commandType: CommandType.StoredProcedure);

                return Ok(new
                {
                    exitoso = true
                });
            }
            catch (Exception)
            {
                return StatusCode(500, new
                {
                    exitoso = false,
                    mensaje = "No fue posible marcar la notificación como leída."
                });
            }
        }
    }
}
