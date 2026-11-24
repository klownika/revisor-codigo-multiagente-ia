using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Llm;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios;
using Revisor.CapaNegocios.Agentes;

namespace Revisor.Pruebas
{
    // ---- Subagentes falsos, solo para probar el orquestador ----
    class AgenteQueFalla : AbstractSubAgente
    {
        public override string Nombre => "Roto";
        public override Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct) =>
            throw new InvalidOperationException("boom");
    }

    class AgenteLento : AbstractSubAgente
    {
        public override string Nombre => "Lento";
        public override async Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);   // se cancela por el timeout
            return new EjecucionAgente { Agente = Nombre, Estado = EstadoAgente.Ok };
        }
    }

    [TestClass]
    public class OrquestadorTests
    {
        private const string CodigoConProblema = "string password = \"1234\";";

        private static Orquestador Crear(List<AbstractSubAgente> agentes, int segundos = 5, int reintentos = 0) =>
            new Orquestador(agentes, new DAOMemoria(), 20000, segundos, reintentos);

        private static List<AbstractSubAgente> TresAgentesFalsos()
        {
            var llm = new FakeLlm(demora: TimeSpan.Zero);
            return new() { new AgenteCalidad(llm), new AgenteSeguridad(llm), new AgentePruebas(llm) };
        }

        [TestMethod]
        public async Task FlujoFeliz_TresAgentesOk_EsperaAprobacion()
        {
            var revision = await Crear(TresAgentesFalsos()).Revisar(CodigoConProblema, "ana", "csharp");

            Assert.AreEqual("EsperandoAprobacion", revision.Estado);
            Assert.AreEqual(3, revision.Ejecuciones.Count);
            Assert.IsTrue(revision.Ejecuciones.All(e => e.Estado == EstadoAgente.Ok));
            Assert.AreEqual("fail", revision.Veredicto);   // el password en el código es severidad Alta
        }

        [TestMethod]
        public async Task UnAgenteFalla_LosOtrosSiguen()
        {
            var agentes = TresAgentesFalsos();
            agentes.Add(new AgenteQueFalla());

            var revision = await Crear(agentes).Revisar(CodigoConProblema, "ana", "csharp");

            Assert.AreEqual("EsperandoAprobacion", revision.Estado);
            Assert.AreEqual(1, revision.Ejecuciones.Count(e => e.Estado == EstadoAgente.Fallido));
        }

        [TestMethod]
        public async Task TodosFallan_RevisionFallida()
        {
            var agentes = new List<AbstractSubAgente> { new AgenteQueFalla(), new AgenteQueFalla() };

            var revision = await Crear(agentes).Revisar(CodigoConProblema, "ana", "csharp");

            Assert.AreEqual("Fallida", revision.Estado);
        }

        [TestMethod]
        public async Task Reintentos_SeIntentaVariasVeces()
        {
            var agentes = new List<AbstractSubAgente> { new AgenteQueFalla() };

            var revision = await Crear(agentes, reintentos: 2).Revisar(CodigoConProblema, "ana", "csharp");

            Assert.AreEqual(3, revision.Ejecuciones[0].Intentos);   // 1 intento + 2 reintentos
        }

        [TestMethod]
        public async Task AgenteLento_TiempoAgotado()
        {
            var agentes = new List<AbstractSubAgente> { new AgenteLento() };

            var revision = await Crear(agentes, segundos: 1).Revisar(CodigoConProblema, "ana", "csharp");

            Assert.AreEqual(EstadoAgente.TiempoAgotado, revision.Ejecuciones[0].Estado);
        }

        [TestMethod]
        public async Task CodigoVacio_LanzaArgumentException()
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => Crear(TresAgentesFalsos()).Revisar("   ", "ana", "csharp"));
        }

        [TestMethod]
        public async Task NoPuedeAprobarSuPropioCodigo()
        {
            var orquestador = Crear(TresAgentesFalsos());
            var revision = await orquestador.Revisar(CodigoConProblema, "ana", "csharp");

            await Assert.ThrowsExactlyAsync<InvalidOperationException>(
                () => orquestador.Decidir(revision.Id, true, "ana", null));
        }

        [TestMethod]
        public async Task OtroRevisorPuedeAprobar()
        {
            var orquestador = Crear(TresAgentesFalsos());
            var revision = await orquestador.Revisar(CodigoConProblema, "ana", "csharp");

            var decidida = await orquestador.Decidir(revision.Id, true, "luis", "ok");

            Assert.AreEqual("Completada", decidida.Estado);
        }
    }
}
