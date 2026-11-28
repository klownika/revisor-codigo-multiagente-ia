using Microsoft.AspNetCore.Mvc;
using Revisor.CapaNegocios;
namespace Revisor.ServicioWeb.Controllers
{
    // Contratos de entrada (lo que manda el cliente)
    public record SolicitudRevision(string Codigo, string Autor, string Lenguaje = "csharp");
    public record SolicitudDecision(string Revisor, string? Comentario);

    // Capa de presentación: solo recibe HTTP, llama al Orquestador y traduce errores a códigos HTTP.
    [ApiController]
    [Route("api/revisiones")]
    public class RevisionesController : ControllerBase
    {
        private readonly Orquestador orquestador;
        private readonly ILogger<RevisionesController> logger;

        public RevisionesController(Orquestador orquestador, ILogger<RevisionesController> logger)
        {
            this.orquestador = orquestador;
            this.logger = logger;
        }

        // Responde al instante con el id (202) y procesa en segundo plano:
        // el front consulta GET /{id} cada segundo para mostrar el avance de los agentes.
        [HttpPost]
        public async Task<IActionResult> Crear(SolicitudRevision solicitud)
        {
            try
            {
                var revision = await orquestador.CrearRevision(solicitud.Codigo, solicitud.Autor, solicitud.Lenguaje);
                _ = Task.Run(async () =>
                {
                    try { await orquestador.ProcesarRevision(revision.Id); }
                    catch (Exception ex) { logger.LogError(ex, "Error procesando la revisión {Id}", revision.Id); }
                });
                return Accepted(new { id = revision.Id });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { error = ex.Message });   // 400: entrada inválida
            }
        }

        [HttpGet]
        public async Task<IActionResult> Listar() => Ok(await orquestador.Listar());

        [HttpGet("{id}")]
        public async Task<IActionResult> Obtener(string id)
        {
            var revision = await orquestador.Obtener(id);
            return revision == null ? NotFound() : Ok(revision);
        }

        [HttpPost("{id}/aprobar")]
        public Task<IActionResult> Aprobar(string id, SolicitudDecision d) => Decidir(id, true, d);

        [HttpPost("{id}/rechazar")]
        public Task<IActionResult> Rechazar(string id, SolicitudDecision d) => Decidir(id, false, d);

        private async Task<IActionResult> Decidir(string id, bool aprobado, SolicitudDecision d)
        {
            try
            {
                return Ok(await orquestador.Decidir(id, aprobado, d.Revisor, d.Comentario));
            }
            catch (KeyNotFoundException) { return NotFound(); }                                   // 404
            catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }       // 400
            catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); } // 409: estado no permite
        }
    }
}
