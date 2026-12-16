using System.Security.Claims;
using CharlieShop.Models;
using CharlieShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CharlieShop.Controllers
{
    [Authorize(Roles = "ADMINISTRADOR")]
    public class AsistenteController : Controller
    {
        private readonly AsistenteConversationService _conversationService;

        public AsistenteController(
            AsistenteConversationService conversationService)
        {
            _conversationService = conversationService;
        }

        private int ObtenerUsuarioId()
        {
            string? usuarioIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(usuarioIdClaim, out int usuarioId))
            {
                throw new UnauthorizedAccessException(
                    "No se pudo identificar al usuario autenticado."
                );
            }

            return usuarioId;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearConversacion()
        {
            int usuarioId = ObtenerUsuarioId();

            int conversacionId =
                await _conversationService.CrearConversacionAsync(usuarioId);

            return Ok(new
            {
                exito = true,
                conversacionId
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EnviarMensaje(
            [FromBody] AsistenteRequest request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.Mensaje) ||
                request.ConversacionId <= 0)
            {
                return BadRequest(new
                {
                    exito = false,
                    error = "Datos de solicitud inválidos."
                });
            }

            int usuarioId = ObtenerUsuarioId();

            var resultado = await _conversationService.EnviarMensajeAsync(
                request.ConversacionId,
                usuarioId,
                request.Mensaje.Trim()
            );

            if (!resultado.Exito)
            {
                return StatusCode(502, resultado);
            }

            return Ok(resultado);
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerHistorial(int conversacionId)
        {
            if (conversacionId <= 0)
            {
                return BadRequest(new
                {
                    exito = false,
                    error = "Identificador de conversación inválido."
                });
            }

            int usuarioId = ObtenerUsuarioId();

            try
            {
                var historial = await _conversationService.ObtenerHistorialAsync(
                    conversacionId,
                    usuarioId
                );

                return Ok(historial);
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarConversacion(int conversacionId)
        {
            if (conversacionId <= 0)
            {
                return BadRequest(new
                {
                    exito = false,
                    error = "Identificador de conversación inválido."
                });
            }

            int usuarioId = ObtenerUsuarioId();

            bool eliminada = await _conversationService.EliminarConversacionAsync(
                conversacionId,
                usuarioId
            );

            if (!eliminada)
            {
                return NotFound(new
                {
                    exito = false,
                    error = "La conversación no existe o no tienes permiso para eliminarla."
                });
            }

            return Ok(new
            {
                exito = true,
                conversacionId,
                mensaje = "La conversación se eliminó correctamente."
            });
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerConversaciones()
        {
            int usuarioId = ObtenerUsuarioId();

            var conversaciones =
                await _conversationService.ObtenerConversacionesAsync(usuarioId);

            return Ok(conversaciones);
        }
    }
}
