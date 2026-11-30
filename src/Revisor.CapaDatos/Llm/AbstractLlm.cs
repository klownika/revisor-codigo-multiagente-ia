using System;
using System.Collections.Generic;
using System.Text;

namespace Revisor.CapaDatos.Llm
{
    // Proveedor = quién respondió de verdad ("Gemini", "Groq", "Fake"): sirve para la trazabilidad
    public record RespuestaLlm(string Contenido, int Tokens, string Proveedor);

    // Patrón ADAPTER: los agentes hablan con esta clase, no con Gemini ni con Groq directamente.
    public abstract class AbstractLlm
    {
        public abstract string Nombre { get; }
        public abstract Task<RespuestaLlm> Completar(string instruccionSistema, string contenidoUsuario, CancellationToken ct);
    }
}
