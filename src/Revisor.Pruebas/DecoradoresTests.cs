using System;
using System.Collections.Generic;
using System.Text;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Revisor.CapaDatos.Entidades;
using Revisor.CapaNegocios.Agentes;

namespace Revisor.Pruebas
{
    [TestClass]
    public class DecoradoresTests
    {
        [TestMethod]
        public async Task AgenteLento_TiempoAgotado_YConservaElRegex()
        {
            var agente = new DecoradorTolerancia(new DecoradorTimeout(new AgenteLento(), TimeSpan.FromMilliseconds(200)));
            var r = await agente.Revisar("int x = 1;", default);
            Assert.AreEqual(EstadoAgente.TiempoAgotado, r.Estado);
            Assert.IsTrue(r.Hallazgos.Any(h => h.Regla == "REGEX_LENTO"));   // lo determinista no se pierde
        }

        [TestMethod]
        public async Task JsonInvalidoUnaVez_SeReintentaYFunciona()
        {
            var r = await new DecoradorReintento(new AgenteFallaUnaVez(), reintentos: 1, esperaMs: 0).Revisar("int x = 1;", default);
            Assert.AreEqual(EstadoAgente.Ok, r.Estado);
            Assert.AreEqual(2, r.Intentos);
        }

        [TestMethod]
        public async Task Error404_NoSeReintenta()
        {
            var falso = new AgenteFallaUnaVez(new HttpRequestException("404", null, HttpStatusCode.NotFound));
            var r = await new DecoradorTolerancia(new DecoradorReintento(falso, reintentos: 1, esperaMs: 0)).Revisar("int x = 1;", default);
            Assert.AreEqual(EstadoAgente.Fallido, r.Estado);
            Assert.AreEqual(1, falso.Llamadas);   // no insistió: el modelo o la clave están mal
        }

        [TestMethod]
        public async Task Error503_SiSeReintenta()
        {
            var falso = new AgenteFallaUnaVez(new HttpRequestException("503", null, HttpStatusCode.ServiceUnavailable));
            var r = await new DecoradorReintento(falso, reintentos: 1, esperaMs: 0).Revisar("int x = 1;", default);
            Assert.AreEqual(EstadoAgente.Ok, r.Estado);
            Assert.AreEqual(2, falso.Llamadas);
        }

        [TestMethod]
        public async Task CadenaCompleta_MideDuracion()
        {
            var agente = FabricaSubAgentes.Envolver(new AgenteFallaUnaVez(), NullLogger.Instance, TimeSpan.FromSeconds(5), 1, esperaMs: 0);
            var r = await agente.Revisar("int x = 1;", default);
            Assert.AreEqual(EstadoAgente.Ok, r.Estado);
            Assert.IsTrue(r.DuracionMs >= 0);
        }
    }
}