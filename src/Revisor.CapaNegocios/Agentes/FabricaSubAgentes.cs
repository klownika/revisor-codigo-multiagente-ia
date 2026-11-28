using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Extensions.Logging;
using Revisor.CapaDatos.Llm;

namespace Revisor.CapaNegocios.Agentes
{
    // Arma los subagentes ya envueltos con sus decoradores
    // (como en el lab: new Gps(new AireAcondicionado(new Economico()))).
    // Agregar un subagente nuevo = crear su clase + UNA línea aquí. El Orquestador no cambia.
    public static class FabricaSubAgentes
    {
        public static List<AbstractSubAgente> Crear(AbstractLlm llm, ILogger logger, TimeSpan limite, int reintentos) => new()
        {
            Envolver(new AgenteCalidad(llm), logger, limite, reintentos),
            Envolver(new AgenteSeguridad(llm), logger, limite, reintentos),
            Envolver(new AgentePruebas(llm), logger, limite, reintentos),
        };

        public static AbstractSubAgente Envolver(AbstractSubAgente agente, ILogger logger, TimeSpan limite, int reintentos, int esperaMs = 1000) =>
            new DecoradorLog(
                new DecoradorTolerancia(
                    new DecoradorTimeout(
                        new DecoradorReintento(agente, reintentos, esperaMs),
                        limite)),
                logger);
    }
}
