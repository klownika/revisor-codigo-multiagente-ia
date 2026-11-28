using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios.Agentes;
using Revisor.CapaNegocios.Estado;
using Revisor.CapaNegocios.Validacion;
using Revisor.CapaNegocios.Pipeline;

namespace Revisor.CapaNegocios
{
    //El orquestador coordina el flujo de validar, lanzar subagentes en paralelo, conslidar y guardar
    public class Orquestador
    {
        private readonly AbstractDAO dao;
        private readonly AbstractHandler validacion;
        private readonly PipelineRevision pipeline;

        public Orquestador(List<AbstractSubAgente> subagentes, AgentePrincipal principal, AbstractDAO dao, int maxCaracteres)
        {
            if (subagentes.Count < 2)
                throw new ArgumentException("La revisión requiere al menos dos subagentes (regla de negocio).");
            this.dao = dao;
            validacion = FabricaValidacion.Crear(maxCaracteres);
            pipeline = FabricaPipeline.Crear(subagentes, principal, dao);
        }

        public List<string> EtapasPipeline => pipeline.NombresFiltros;

        // CUS01 — Recibir y validar (Chain of Responsibility). ArgumentException → la API responde 400.
        // La validación va ANTES de guardar: una entrada inválida no se persiste.
        public async Task<Revision> CrearRevision(string codigo, string autor, string lenguaje = "csharp")
        {
            var error = validacion.Validar(codigo);
            if (error != null) throw new ArgumentException(error);
            if (string.IsNullOrWhiteSpace(autor)) throw new ArgumentException("Debe indicar el autor.");

            var revision = new Revision { Codigo = codigo, Autor = autor.Trim(), Lenguaje = lenguaje };
            await dao.Insertar(revision);
            return revision;
        }

        // Pasa la revisión por la tubería de filtros
        public async Task ProcesarRevision(string id, CancellationToken ct = default)
        {
            var revision = await dao.Obtener(id) ?? throw new KeyNotFoundException("Revisión no encontrada.");
            await pipeline.Ejecutar(new ContextoPipeline(revision), ct);
        }

        // Atajo: crear + procesar y devolver el resultado completo (lo usan las pruebas)
        public async Task<Revision> Revisar(string codigo, string autor, string lenguaje = "csharp", CancellationToken ct = default)
        {
            var revision = await CrearRevision(codigo, autor, lenguaje);
            await ProcesarRevision(revision.Id, ct);
            return (await dao.Obtener(revision.Id))!;
        }

        // CUS05 — Decisión humana (R7)
        public async Task<Revision> Decidir(string id, bool aprobado, string revisor, string? comentario)
        {
            var revision = await dao.Obtener(id) ?? throw new KeyNotFoundException("Revisión no encontrada.");
            var contexto = new ContextoRevision(revision);
            if (aprobado) contexto.Aprobar(revisor, comentario);
            else contexto.Rechazar(revisor, comentario);
            await dao.Actualizar(revision);
            return revision;
        }

        public Task<Revision?> Obtener(string id) => dao.Obtener(id);        // CUS02 / CUS04
        public Task<List<Revision>> Listar() => dao.Listar();                // CUS03
    }
}
