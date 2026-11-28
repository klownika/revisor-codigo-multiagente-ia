using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios.Agentes;
using Revisor.CapaNegocios.Estado;

namespace Revisor.CapaNegocios.Pipeline
{
    // PATRÓN TUBERÍAS Y FILTROS (semana 9): la revisión pasa por filtros pequeños, en orden.
    //   FInicio → FHerramientas → FPlanificacion → FEjecucion → FConsolidacion → FSintesis → FCierre
    // Los filtros no se conocen entre sí: solo leen y escriben en el ContextoPipeline que viaja por la tubería.
    // Cada filtro dice en un comentario qué LEE y qué ESCRIBE.

    // Lo que viaja por la tubería (uno nuevo por cada revisión)
    public class ContextoPipeline
    {
        public Revision Revision { get; }
        public ContextoRevision Estado { get; }                                        // patrón State
        public Dictionary<string, List<Hallazgo>> Regex { get; } = new();             // FHerramientas → FPlanificacion

        public ContextoPipeline(Revision revision)
        {
            Revision = revision;
            Estado = new ContextoRevision(revision);
        }
    }

    // Contrato de un filtro
    public abstract class AbstractFiltro
    {
        public virtual string Nombre => GetType().Name;
        public abstract Task Procesar(ContextoPipeline ctx, CancellationToken ct);
    }

    // Empuja el contexto de un filtro al siguiente, mide cada etapa y, si algo explota, deja la revisión "Fallida"
    public class PipelineRevision
    {
        private readonly List<AbstractFiltro> filtros;
        private readonly AbstractDAO dao;

        public PipelineRevision(List<AbstractFiltro> filtros, AbstractDAO dao)
        {
            this.filtros = filtros;
            this.dao = dao;
        }

        public List<string> NombresFiltros => filtros.Select(f => f.Nombre).ToList();

        public async Task Ejecutar(ContextoPipeline ctx, CancellationToken ct)
        {
            var total = Stopwatch.StartNew();
            foreach (var filtro in filtros)
            {
                var reloj = Stopwatch.StartNew();
                try
                {
                    await filtro.Procesar(ctx, ct);
                    ctx.Revision.Etapas.Add(new EtapaPipeline { Filtro = filtro.Nombre, DuracionMs = reloj.ElapsedMilliseconds, Ok = true });
                }
                catch (Exception)
                {
                    ctx.Revision.Etapas.Add(new EtapaPipeline { Filtro = filtro.Nombre, DuracionMs = reloj.ElapsedMilliseconds, Ok = false });
                    ctx.Revision.Estado = "Fallida";                      // nunca queda colgada en "EnEjecucion"
                    ctx.Revision.Error = $"Error interno en la etapa {filtro.Nombre}.";
                    ctx.Revision.DuracionTotalMs = total.ElapsedMilliseconds;
                    await dao.Actualizar(ctx.Revision);
                    throw;
                }
            }
        }
    }

    // ───────────────────────── LOS 7 FILTROS ─────────────────────────

    // 1. FInicio — ESCRIBE: Estado (Pendiente → EnEjecucion)
    public class FInicio : AbstractFiltro
    {
        private readonly AbstractDAO dao;
        public FInicio(AbstractDAO dao) { this.dao = dao; }

        public override async Task Procesar(ContextoPipeline ctx, CancellationToken ct)
        {
            ctx.Estado.Iniciar();
            await dao.Actualizar(ctx.Revision);
        }
    }

    // 2. FHerramientas — LEE: Codigo. ESCRIBE: Regex.
    //    REGLA: el regex de TODOS corre siempre (0 tokens); el plan solo decide quién usa IA.
    public class FHerramientas : AbstractFiltro
    {
        private readonly List<AbstractSubAgente> subagentes;
        public FHerramientas(List<AbstractSubAgente> subagentes) { this.subagentes = subagentes; }

        public override Task Procesar(ContextoPipeline ctx, CancellationToken ct)
        {
            foreach (var a in subagentes)
                ctx.Regex[a.Nombre] = a.AnalisisDeterminista(ctx.Revision.Codigo);
            return Task.CompletedTask;
        }
    }

    // 3. FPlanificacion — LEE: Codigo, Regex. ESCRIBE: Plan, Ejecuciones (EnEjecucion u Omitido)
    public class FPlanificacion : AbstractFiltro
    {
        private readonly AgentePrincipal principal;
        private readonly List<string> nombres;
        private readonly AbstractDAO dao;

        public FPlanificacion(AgentePrincipal principal, List<AbstractSubAgente> subagentes, AbstractDAO dao)
        {
            this.principal = principal;
            nombres = subagentes.Select(a => a.Nombre).ToList();
            this.dao = dao;
        }

        public override async Task Procesar(ContextoPipeline ctx, CancellationToken ct)
        {
            var r = ctx.Revision;
            r.Plan = await principal.Planificar(r.Codigo, nombres, ctx.Regex, ct);
            r.Ejecuciones = nombres.Select(n => r.Plan.Subagentes.Contains(n)
                ? new EjecucionAgente { Agente = n, Estado = EstadoAgente.EnEjecucion }
                : new EjecucionAgente { Agente = n, Estado = EstadoAgente.Omitido, Hallazgos = ctx.Regex[n] }).ToList();
            await dao.Actualizar(r);
        }
    }

    // 4. FEjecucion — LEE: Plan. ESCRIBE: Ejecuciones. Los elegidos trabajan EN PARALELO (Mediator):
    //    cada vez que uno termina se guarda, así el front muestra el progreso en vivo.
    public class FEjecucion : AbstractFiltro
    {
        private readonly List<AbstractSubAgente> subagentes;
        private readonly AbstractDAO dao;

        public FEjecucion(List<AbstractSubAgente> subagentes, AbstractDAO dao)
        {
            this.subagentes = subagentes;
            this.dao = dao;
        }

        public override async Task Procesar(ContextoPipeline ctx, CancellationToken ct)
        {
            var r = ctx.Revision;
            var candado = new SemaphoreSlim(1, 1);
            var tareas = subagentes
                .Where(a => r.Plan!.Subagentes.Contains(a.Nombre))
                .Select(async agente =>
                {
                    var ejecucion = await agente.Revisar(r.Codigo, ct);   // nunca lanza: lo protegen los decoradores
                    await candado.WaitAsync(ct);
                    try
                    {
                        var i = r.Ejecuciones.FindIndex(e => e.Agente == ejecucion.Agente);
                        if (i >= 0) r.Ejecuciones[i] = ejecucion;
                        await dao.Actualizar(r);
                    }
                    finally { candado.Release(); }
                });
            await Task.WhenAll(tareas);
        }
    }

    // 5. FConsolidacion — LEE: Ejecuciones. ESCRIBE: HallazgosFinales, Veredicto (pass / fail / incompleto)
    public class FConsolidacion : AbstractFiltro
    {
        public override Task Procesar(ContextoPipeline ctx, CancellationToken ct)
        {
            var r = ctx.Revision;
            (r.HallazgosFinales, r.Veredicto) = Consolidador.Consolidar(r.Ejecuciones, r.Codigo.Split('\n').Length);
            return Task.CompletedTask;
        }
    }

    // 6. FSintesis — LEE: HallazgosFinales, Veredicto, Ejecuciones. ESCRIBE: Sintesis
    public class FSintesis : AbstractFiltro
    {
        private readonly AgentePrincipal principal;
        public FSintesis(AgentePrincipal principal) { this.principal = principal; }

        public override async Task Procesar(ContextoPipeline ctx, CancellationToken ct) =>
            ctx.Revision.Sintesis = await principal.Sintetizar(ctx.Revision, ct);
    }

    // 7. FCierre (sumidero) — ESCRIBE: Estado (→ EsperandoAprobacion o Fallida), DuracionTotalMs y guarda.
    //    Si hay algo que mostrar (aunque todos los LLM fallaran, el regex cuenta) → espera al humano.
    public class FCierre : AbstractFiltro
    {
        private readonly AbstractDAO dao;
        public FCierre(AbstractDAO dao) { this.dao = dao; }

        public override async Task Procesar(ContextoPipeline ctx, CancellationToken ct)
        {
            var r = ctx.Revision;
            ctx.Estado.Terminar(r.Ejecuciones.Any(e => e.Estado == EstadoAgente.Ok) || r.HallazgosFinales.Count > 0);
            r.DuracionTotalMs = r.Etapas.Sum(e => e.DuracionMs);
            await dao.Actualizar(r);
        }
    }

    // Arma la tubería en orden (como FabricaValidacion arma la cadena)
    public static class FabricaPipeline
    {
        public static PipelineRevision Crear(List<AbstractSubAgente> subagentes, AgentePrincipal principal, AbstractDAO dao) =>
            new(new List<AbstractFiltro>
            {
                new FInicio(dao),
                new FHerramientas(subagentes),
                new FPlanificacion(principal, subagentes, dao),
                new FEjecucion(subagentes, dao),
                new FConsolidacion(),
                new FSintesis(principal),
                new FCierre(dao),
            }, dao);
    }
}
