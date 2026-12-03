using System.Security.Claims;
using CharlieShop.Models;
using CharlieShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CharlieShop.Controllers
{
    [Authorize]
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
            return int.Parse(
                User.FindFirstValue(ClaimTypes.NameIdentifier)!
            );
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
                string.IsNullOrWhiteSpace(request.Mensaje))
            {
                return BadRequest(new
                {
                    exito = false,
                    error = "Datos de solicitud inválidos."
                });
            }

            int usuarioId = ObtenerUsuarioId();

            int conversacionId =
                await _conversationService.CrearConversacionAsync(usuarioId);

            var resultado = await _conversationService.EnviarMensajeAsync(
                conversacionId,
                usuarioId,
                request.Mensaje
            );

            if (!resultado.Exito)
            {
                return StatusCode(502, resultado);
            }

            return Ok(resultado);
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerHistorial()
        {
            int usuarioId = ObtenerUsuarioId();

            int conversacionId =
                await _conversationService.CrearConversacionAsync(usuarioId);

            var historial = await _conversationService.ObtenerHistorialAsync(
                conversacionId,
                usuarioId
            );

            return Ok(historial);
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
