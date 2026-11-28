using System;
using System.Collections.Generic;
using System.Text;
using System.Net;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Llm;
using Revisor.CapaNegocios.Agentes;

namespace Revisor.Pruebas
{
    // ---- Dobles de prueba (subagentes y LLM falsos) ----

    // Subagente que tarda demasiado (para probar el timeout). Su "regex" sí encuentra algo.
    class AgenteLento : AbstractSubAgente
    {
        public override string Nombre => "Lento";
        public override List<Hallazgo> AnalisisDeterminista(string codigo) =>
            new() { new Hallazgo { Agente = Nombre, Regla = "REGEX_LENTO", Severidad = Severidad.Alta, Linea = 1 } };
        public override async Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);   // se cancela por el timeout
            return new EjecucionAgente { Agente = Nombre, Estado = EstadoAgente.Ok };
        }
    }

    // Falla la primera vez con el error indicado y luego funciona (para probar el reintento)
    class AgenteFallaUnaVez : AbstractSubAgente
    {
        private readonly Exception error;
        public int Llamadas { get; private set; }
        public AgenteFallaUnaVez(Exception? error = null) { this.error = error ?? new FormatException("JSON inválido"); }
        public override string Nombre => "FallaUnaVez";
        public override List<Hallazgo> AnalisisDeterminista(string codigo) => new();
        public override Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            Llamadas++;
            if (Llamadas == 1) throw error;
            return Task.FromResult(new EjecucionAgente { Agente = Nombre, Estado = EstadoAgente.Ok });
        }
    }

    // LLM que siempre falla con un código HTTP (para probar el respaldo Groq y los respaldos del agente principal)
    class LlmQueFalla : AbstractLlm
    {
        private readonly HttpStatusCode codigo;
        public LlmQueFalla(HttpStatusCode codigo = HttpStatusCode.ServiceUnavailable) { this.codigo = codigo; }
        public override string Nombre => "Caido";
        public override Task<RespuestaLlm> Completar(string s, string u, CancellationToken ct) =>
            throw new HttpRequestException($"HTTP {(int)codigo}", null, codigo);
    }

    // LLM con un plan fijo (para controlar qué decide el agente principal)
    class LlmGuionado : AbstractLlm
    {
        private readonly string plan;
        public LlmGuionado(string plan) { this.plan = plan; }
        public override string Nombre => "Guionado";
        public override Task<RespuestaLlm> Completar(string sistema, string usuario, CancellationToken ct) =>
            Task.FromResult(new RespuestaLlm(
                sistema.StartsWith("TIPO: PLAN") ? plan
              : sistema.StartsWith("TIPO: SINTESIS") ? FakeLlm.RespuestaSintesis
              : FakeLlm.RespuestaHallazgos, 0, Nombre));
    }
}