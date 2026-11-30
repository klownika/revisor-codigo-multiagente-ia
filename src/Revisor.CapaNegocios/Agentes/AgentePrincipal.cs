using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Llm;

namespace Revisor.CapaNegocios.Agentes
{
    // AGENTE PRINCIPAL (patrón Planificador–Ejecutor). Hace lo que pide el enunciado (R2):
    //   PLANIFICAR → decide qué subagentes hacen análisis con IA para ESTE código
    //   SINTETIZAR → redacta el resumen final para el revisor humano
    // Si el LLM falla, usa un RESPALDO por código: la revisión nunca se cae por culpa del agente principal.
    public class AgentePrincipal
    {
        public const string Obligatorio = "Seguridad";   // regla de negocio: la seguridad nunca se omite

        private readonly AbstractLlm llm;
        private readonly TimeSpan limite;

        public AgentePrincipal(AbstractLlm llm, TimeSpan limite)
        {
            this.llm = llm;
            this.limite = limite;
        }

        // ─── PLANIFICAR ───
        public async Task<PlanRevision> Planificar(string codigo, List<string> disponibles,
                                                   Dictionary<string, List<Hallazgo>> regex, CancellationToken ct)
        {
            PlanRevision plan;
            try
            {
                var resumenRegex = regex.SelectMany(r => r.Value.Select(h =>
                    new { agente = r.Key, h.Regla, severidad = h.Severidad.ToString(), h.Linea }));
                var instrucciones = CargadorPrompts.Cargar("principal-planificar.md")
                    .Replace("{{SUBAGENTES}}", string.Join(", ", disponibles))
                    .Replace("{{HALLAZGOS_HERRAMIENTAS}}", JsonSerializer.Serialize(resumenRegex));

                var respuesta = await PreguntarAlLlm(instrucciones, $"<codigo>\n{codigo}\n</codigo>", ct);

                using var doc = JsonDocument.Parse(LimpiarJson(respuesta.Contenido));
                var elegidos = doc.RootElement.GetProperty("subagentes").EnumerateArray()
                    .Select(e => e.GetString() ?? "")
                    .Where(n => disponibles.Contains(n))          // nombres inventados por el LLM se ignoran
                    .Distinct().ToList();
                var motivo = doc.RootElement.TryGetProperty("motivo", out var m) ? m.GetString() ?? "" : "";
                plan = new PlanRevision { Subagentes = elegidos, Motivo = motivo, Origen = $"LLM ({respuesta.Proveedor})" };
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                plan = new PlanRevision { Subagentes = disponibles.ToList(), Motivo = "El LLM no pudo planificar: se usan todos.", Origen = "Respaldo" };
            }

            // Reglas de negocio que el LLM NO puede saltarse:
            if (disponibles.Contains(Obligatorio) && !plan.Subagentes.Contains(Obligatorio))
                plan.Subagentes.Add(Obligatorio);                                   // a) Seguridad siempre
            foreach (var n in disponibles.Where(n => regex[n].Count > 0 && !plan.Subagentes.Contains(n)))
                plan.Subagentes.Add(n);                                             // b) si su regex encontró algo, va
            foreach (var n in disponibles.Where(n => !plan.Subagentes.Contains(n)))
                if (plan.Subagentes.Count < 2) plan.Subagentes.Add(n);              // c) mínimo 2 subagentes

            plan.Omitidos = disponibles.Where(n => !plan.Subagentes.Contains(n)).ToList();
            return plan;
        }

        // ─── SINTETIZAR ───
        public async Task<string> Sintetizar(Revision r, CancellationToken ct)
        {
            try
            {
                var hallazgos = r.HallazgosFinales.Take(20).Select(h => new { h.Agente, severidad = h.Severidad.ToString(), h.Linea, h.Regla, h.Mensaje });
                var ejecuciones = r.Ejecuciones.Select(e => new { e.Agente, estado = e.Estado.ToString() });
                var instrucciones = CargadorPrompts.Cargar("principal-sintetizar.md")
                    .Replace("{{VEREDICTO}}", r.Veredicto)
                    .Replace("{{EJECUCIONES}}", JsonSerializer.Serialize(ejecuciones));

                var respuesta = await PreguntarAlLlm(instrucciones, $"<hallazgos>\n{JsonSerializer.Serialize(hallazgos)}\n</hallazgos>", ct);

                using var doc = JsonDocument.Parse(LimpiarJson(respuesta.Contenido));
                var texto = doc.RootElement.GetProperty("sintesis").GetString();
                if (!string.IsNullOrWhiteSpace(texto)) return texto;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { }

            // RESPALDO: resumen armado por código
            var graves = r.HallazgosFinales.Count(h => h.Severidad >= Severidad.Alta);
            var sinTerminar = r.Ejecuciones.Where(e => e.Estado is EstadoAgente.Fallido or EstadoAgente.TiempoAgotado).Select(e => e.Agente).ToList();
            return $"Veredicto {r.Veredicto}: {r.HallazgosFinales.Count} hallazgos, {graves} de severidad Alta o Crítica." +
                   (sinTerminar.Count > 0 ? $" No terminaron: {string.Join(", ", sinTerminar)}." : "") +
                   " (Resumen automático: el LLM no estuvo disponible.)";
        }

        // Llamada al LLM con su propio límite de tiempo
        private async Task<RespuestaLlm> PreguntarAlLlm(string instrucciones, string contenido, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(limite);
            return await llm.Completar(instrucciones, contenido, cts.Token);
        }

        private static string LimpiarJson(string json)
        {
            var t = json.Trim();
            if (!t.StartsWith("```")) return t;
            int i = t.IndexOf('{'), f = t.LastIndexOf('}');
            return i >= 0 && f > i ? t[i..(f + 1)] : t;
        }
    }
}
