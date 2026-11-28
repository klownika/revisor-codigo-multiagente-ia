using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaDatos.Llm;
using Revisor.CapaNegocios.Agentes;

namespace Revisor.Pruebas
{
    [TestClass]
    public class AgentesTests
    {
        [TestMethod]
        public async Task Seguridad_DetectaSqlConcatenadoYSecreto()
        {
            var codigo = "var password = \"admin123\";\nvar sql = \"SELECT * FROM Customers WHERE Name = '\" + nombre + \"'\";";
            var r = await new AgenteSeguridad(new FakeLlm(demora: TimeSpan.Zero)).Revisar(codigo, default);
            Assert.IsTrue(r.Hallazgos.Any(h => h.Regla == "SQL_CONCATENADO"));
            Assert.IsTrue(r.Hallazgos.Any(h => h.Regla == "SECRETO_EN_CODIGO"));
            Assert.AreEqual("Fake", r.ProveedorLlm);
        }

        [TestMethod]
        public async Task LlmDevuelveTextoNoJson_QuedaFallido_PeroConservaElRegex()
        {
            var llmRoto = new FakeLlm(respuesta: "lo siento, no puedo responder en JSON", demora: TimeSpan.Zero);
            var agente = FabricaSubAgentes.Envolver(new AgenteSeguridad(llmRoto), NullLogger.Instance, TimeSpan.FromSeconds(5), 1, esperaMs: 0);
            var r = await agente.Revisar("var password = \"123\";", default);
            Assert.AreEqual(EstadoAgente.Fallido, r.Estado);
            Assert.IsTrue(r.Hallazgos.Any(h => h.Regla == "SECRETO_EN_CODIGO"));
        }

        [TestMethod]
        public async Task GeminiCaido_RespondeGroq()
        {
            var llm = new LlmConRespaldo(new LlmQueFalla(), new FakeLlm(demora: TimeSpan.Zero));
            var r = await new AgenteCalidad(llm).Revisar("int x = 1;", default);
            Assert.AreEqual(EstadoAgente.Ok, r.Estado);
            Assert.AreEqual("Fake", r.ProveedorLlm);   // contestó el de respaldo
        }
    }
}