using System;
using System.Collections.Generic;
using System.Text;

namespace Revisor.CapaDatos.Llm
{
    // Adaptador falso: desarrollar y probar sin gastar cuota ni internet.
    // Responde según el TIPO que declara la primera línea del prompt (plan, síntesis o hallazgos).
    public class FakeLlm : AbstractLlm
    {
        public const string RespuestaPlan =
            """{"subagentes":["Calidad","Seguridad","Pruebas"],"motivo":"FakeLlm: plan de prueba con todos los subagentes."}""";

        public const string RespuestaSintesis =
            """{"sintesis":"FakeLlm: síntesis de prueba generada sin llamar a Gemini."}""";
            
        public const string RespuestaHallazgos =
            """{"hallazgos":[{"severidad":"Baja","linea":1,"regla":"FAKE","mensaje":"Hallazgo de prueba del LLM falso","sugerencia":"Ninguna"}]}""";

        private readonly string? respuestaFija;
        private readonly TimeSpan demora;

        public FakeLlm(string? respuesta = null, TimeSpan? demora = null)
        {
            respuestaFija = respuesta;
            this.demora = demora ?? TimeSpan.FromMilliseconds(300);
        }

        public override string Nombre => "Fake";

        public override async Task<RespuestaLlm> Completar(string instruccionSistema, string contenidoUsuario, CancellationToken ct)
        {
            await Task.Delay(demora, ct);
            if (respuestaFija != null) return new RespuestaLlm(respuestaFija, 0, Nombre);

            var respuesta = instruccionSistema.StartsWith("TIPO: PLAN") ? RespuestaPlan
                          : instruccionSistema.StartsWith("TIPO: SINTESIS") ? RespuestaSintesis
                          : RespuestaHallazgos;
            return new RespuestaLlm(respuesta, 0, Nombre);
        }
    }
}
