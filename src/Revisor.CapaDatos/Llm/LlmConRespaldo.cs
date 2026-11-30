using System;
using System.Collections.Generic;
using System.Text;

namespace Revisor.CapaDatos.Llm
{
    public class LlmConRespaldo : AbstractLlm
    {
        private readonly AbstractLlm principal;
        private readonly AbstractLlm respaldo;

        public LlmConRespaldo(AbstractLlm principal, AbstractLlm respaldo)
        {
            this.principal = principal;
            this.respaldo = respaldo;
        }

        public override string Nombre => $"{principal.Nombre} (respaldo: {respaldo.Nombre})";

        public override async Task<RespuestaLlm> Completar(string instruccionSistema, string contenidoUsuario, CancellationToken ct)
        {
            try
            {
                return await principal.Completar(instruccionSistema, contenidoUsuario, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Si quien llama canceló (timeout del agente), NO se usa el respaldo: ya no hay tiempo
                return await respaldo.Completar(instruccionSistema, contenidoUsuario, ct);
            }
        }
    }
}
