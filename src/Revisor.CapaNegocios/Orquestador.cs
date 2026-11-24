using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios.Agentes;
using Revisor.CapaNegocios.Estado;
using Revisor.CapaNegocios.Validacion;


namespace Revisor.CapaNegocios
{
    //El orquestador coordina el flujo de validar, lanzar subagentes en paralelo, conslidar y guardar
    public class Orquestador
    {
        // Estado interno del orquestador: guarda los agentes, la base de datos y los límites de
        // ejecución recibidos en el constructor.
        private readonly List<AbstractSubAgente> subagentes;
        private readonly AbstractDAO dao;
        private readonly int maxCaracteres;
        private readonly int segundosLimite;
        private readonly int reintentos;

        public Orquestador(List<AbstractSubAgente> subagentes, AbstractDAO dao, int maxCaracteres,
                           int segundosLimite, int reintentos)
        {
            this.subagentes = subagentes;
            this.dao = dao;
            this.maxCaracteres = maxCaracteres;
            this.segundosLimite = segundosLimite;
            this.reintentos = reintentos;
        }

       public async Task <Revision> Revisar(string codigo, string autor,string lenguaje)
        {
            //Validar la entrada (cadena de responsabilidad)
            var error = FabricaValidacion.Crear(maxCaracteres).Validar(codigo);
            if (error != null) throw new ArgumentException(error);

            // Crear la revisión y pasarla a "EnEjecucion"
            var revision = new Revision { Codigo = codigo, Autor = autor, Lenguaje = lenguaje };
            var contexto = new ContextoRevision(revision);
            await dao.Insertar(revision);
            contexto.Iniciar();

            //Lanzar TODOS los subagentes a la vez y esperar a que terminen
            var tareas = subagentes.Select(a => EjecutarConControl(a, codigo));
            var ejecuciones = await Task.WhenAll(tareas);
            revision.Ejecuciones = ejecuciones.ToList();

            //Consolidar: juntar los hallazgos y ordenar del más grave al menos grave
            revision.HallazgosFinales = ejecuciones
                .SelectMany(e => e.Hallazgos)
                .OrderByDescending(h => h.Severidad)
                .ToList();

            //Veredicto: "fail" si hay algo Alta o Critica
            var hayGrave = revision.HallazgosFinales.Any(h => h.Severidad >= Severidad.Alta);
            revision.Veredicto = hayGrave ? "fail" : "pass";

            //Si al menos un subagente respondió bien, pasa a esperar al humano. Si todos fallaron -> Fallida
            var alguienRespondio = ejecuciones.Any(e => e.Estado == EstadoAgente.Ok);
            contexto.Terminar(alguienRespondio);

            await dao.Actualizar(revision);
            return revision;
        
        }

        //Ejecuta UN subagente con límite de tiempo y reintentos.
        //Nunca lanza excepción: si falla, devuelve una ejecución marcada como Fallido/TiempoAgotado.
        private async Task<EjecucionAgente> EjecutarConControl(AbstractSubAgente agente, string codigo)
        {
            var reloj = Stopwatch.StartNew();
            var resultado = new EjecucionAgente { Agente = agente.Nombre };

            for (int intento = 1; intento <= reintentos + 1; intento++)
            {
                resultado.Intentos = intento;
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(segundosLimite));
                try
                {
                    var ok = await agente.Revisar(codigo, cts.Token);
                    ok.Intentos = intento;
                    ok.DuracionMs = reloj.ElapsedMilliseconds;
                    return ok;
                }
                catch (OperationCanceledException)
                {
                    resultado.Estado = EstadoAgente.TiempoAgotado;
                    resultado.Error = $"Superó {segundosLimite} segundos.";
                }
                catch (Exception ex)
                {
                    resultado.Estado = EstadoAgente.Fallido;
                    resultado.Error = ex.Message;
                }
            }

            resultado.DuracionMs = reloj.ElapsedMilliseconds;
            return resultado;
        }

        //Decisión humana (R7): aprobar o rechazar una revisión que está esperando
        public async Task<Revision> Decidir(string id, bool aprobado, string revisor, string? comentario)
        {
            var revision = await dao.Obtener(id) ?? throw new KeyNotFoundException("Revisión no encontrada.");
            var contexto = new ContextoRevision(revision);

            if (aprobado) contexto.Aprobar(revisor, comentario);
            else contexto.Rechazar(revisor, comentario);

            await dao.Actualizar(revision);
            return revision;
        }

        public Task<Revision?> Obtener(string id) => dao.Obtener(id);
        public Task<List<Revision>> Listar() => dao.Listar();

    }
}
