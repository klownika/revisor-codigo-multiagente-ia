using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Llm;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios;
using Revisor.CapaNegocios.Agentes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Revisor.Pruebas
{
    [TestClass]
    public class OrquestadorTests
    {
        private const string CodigoConProblema = "string password = \"1234\";";

        // Arma el sistema completo como Program.cs, pero con un LLM y un DAO de prueba
        private static Orquestador Crear(AbstractLlm? llm = null)
        {
            llm ??= new FakeLlm(demora: TimeSpan.Zero);
            var subagentes = FabricaSubAgentes.Crear(llm, NullLogger.Instance, TimeSpan.FromSeconds(5), reintentos: 0);
            return new Orquestador(subagentes, new AgentePrincipal(llm, TimeSpan.FromSeconds(5)), new DAOMemoria(), 20000);
        }

        [TestMethod]
        public async Task FlujoFeliz_ConPlanSintesisYTresAgentes()
        {
            var r = await Crear().Revisar(CodigoConProblema, "ana");
            Assert.AreEqual("EsperandoAprobacion", r.Estado);
            Assert.AreEqual(3, r.Plan!.Subagentes.Count);
            Assert.IsTrue(r.Ejecuciones.All(e => e.Estado == EstadoAgente.Ok));
            Assert.AreEqual("fail", r.Veredicto);             // el password en el código es severidad Alta
            Assert.IsFalse(string.IsNullOrWhiteSpace(r.Sintesis));
        }

        [TestMethod]
        public async Task PlanSinSeguridad_ElAgentePrincipalLaAgrega()
        {
            var r = await Crear(new LlmGuionado("""{"subagentes":["Calidad"],"motivo":"x"}""")).Revisar("int Sumar(int a, int b) => a + b;", "ana");
            CollectionAssert.Contains(r.Plan!.Subagentes, "Seguridad");
            CollectionAssert.Contains(r.Plan.Omitidos, "Pruebas");
            Assert.AreEqual(EstadoAgente.Omitido, r.Ejecuciones.Single(e => e.Agente == "Pruebas").Estado);
        }

        [TestMethod]
        public async Task SiElRegexDeUnAgenteEncuentraAlgo_ElPlanNoPuedeOmitirlo()
        {
            var r = await Crear(new LlmGuionado("""{"subagentes":["Calidad","Seguridad"],"motivo":"x"}""")).Revisar("double d = new Random().NextDouble();", "ana");
            CollectionAssert.Contains(r.Plan!.Subagentes, "Pruebas");
            Assert.AreEqual("fail", r.Veredicto);             // ALEATORIO_NO_DETERMINISTA es Alta
        }

        [TestMethod]
        public async Task TodosLosLlmCaidos_UsaRespaldosYElRegexLlegaAlHumano()
        {
            var r = await Crear(new LlmQueFalla()).Revisar(CodigoConProblema, "ana");
            Assert.AreEqual("Respaldo", r.Plan!.Origen);
            Assert.AreEqual("EsperandoAprobacion", r.Estado);  // hay un secreto: el humano debe verlo
            Assert.AreEqual("fail", r.Veredicto);
            StringAssert.Contains(r.Sintesis, "Resumen automático");
        }

        [TestMethod]
        public async Task Pipeline_RegistraLasSieteEtapasEnOrden()
        {
            var orquestador = Crear();
            var r = await orquestador.Revisar(CodigoConProblema, "ana");
            CollectionAssert.AreEqual(orquestador.EtapasPipeline, r.Etapas.Select(e => e.Filtro).ToList());
            Assert.AreEqual(7, r.Etapas.Count);
            Assert.IsTrue(r.Etapas.All(e => e.Ok));
        }

        [TestMethod]
        public void Consolidador_QuitaDuplicados_GanaLaMasSevera_YCorrigeLineas()
        {
            var ejecuciones = new List<EjecucionAgente>
            {
                new() { Estado = EstadoAgente.Ok, Hallazgos = { new Hallazgo { Linea = 3, Regla = "X", Severidad = Severidad.Baja } } },
                new() { Estado = EstadoAgente.Ok, Hallazgos = { new Hallazgo { Linea = 3, Regla = "x", Severidad = Severidad.Alta },
                                                                 new Hallazgo { Linea = 999, Regla = "Y", Severidad = Severidad.Info } } },
            };
            var (finales, veredicto) = Consolidador.Consolidar(ejecuciones, totalLineas: 10);
            Assert.AreEqual(2, finales.Count);
            Assert.AreEqual(Severidad.Alta, finales[0].Severidad);
            Assert.IsNull(finales[1].Linea);                  // la línea 999 no existe
            Assert.AreEqual("fail", veredicto);
        }

        [TestMethod]
        public void Consolidador_SinGravesYUnAgenteCaido_EsIncompleto()
        {
            var ejecuciones = new List<EjecucionAgente> { new() { Estado = EstadoAgente.Ok }, new() { Estado = EstadoAgente.TiempoAgotado } };
            Assert.AreEqual("incompleto", Consolidador.Consolidar(ejecuciones, 10).Veredicto);
        }

        [TestMethod]
        public async Task CodigoVacio_LanzaArgumentException()
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => Crear().Revisar("   ", "ana"));
        }

        [TestMethod]
        public void UnSoloSubagente_NoSePermite()
        {
            var llm = new FakeLlm();
            Assert.ThrowsExactly<ArgumentException>(() =>
                new Orquestador(new List<AbstractSubAgente> { new AgenteLento() }, new AgentePrincipal(llm, TimeSpan.FromSeconds(1)), new DAOMemoria(), 20000));
        }

        [TestMethod]
        public async Task NoPuedeAprobarSuPropioCodigo()
        {
            var orquestador = Crear();
            var revision = await orquestador.Revisar(CodigoConProblema, "ana");
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => orquestador.Decidir(revision.Id, true, "ana", null));
        }

        [TestMethod]
        public async Task OtroRevisorPuedeAprobar()
        {
            var orquestador = Crear();
            var revision = await orquestador.Revisar(CodigoConProblema, "ana");
            var decidida = await orquestador.Decidir(revision.Id, true, "luis", "ok");
            Assert.AreEqual("Completada", decidida.Estado);
        }
    }
}
