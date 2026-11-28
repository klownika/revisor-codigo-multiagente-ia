using System;
using System.Collections.Generic;
using System.Text;
using Revisor.CapaDatos.Entidades;

namespace Revisor.CapaNegocios
{
    // Junta los hallazgos de todos los subagentes en un solo reporte y calcula el veredicto.
    public static class Consolidador
    {
        public static (List<Hallazgo> Hallazgos, string Veredicto) Consolidar(IEnumerable<EjecucionAgente> ejecuciones, int totalLineas)
        {
            var lista = ejecuciones.ToList();

            var finales = lista
                .SelectMany(e => e.Hallazgos)
                .Select(h => { if (h.Linea is < 1 || h.Linea > totalLineas) h.Linea = null; return h; }) // 1) línea inventada por el LLM → sin línea
                .GroupBy(h => (h.Linea, Regla: h.Regla.ToUpperInvariant()))   // 2) quitar duplicados
                .Select(g => g.OrderByDescending(h => h.Severidad).First())    // 3) contradicción → gana la más severa
                .OrderByDescending(h => h.Severidad)                           // 4) ordenar por severidad
                .ThenBy(h => h.Linea ?? int.MaxValue)
                .ToList();

            // Veredicto (en este orden):
            //   fail       → hay algo Alta o Crítica (aunque falte un subagente)
            //   incompleto → no hay graves, pero un subagente planificado no terminó (Fallido / TiempoAgotado)
            //   pass       → sin graves y todos los planificados terminaron Ok
            string veredicto;
            if (finales.Any(h => h.Severidad >= Severidad.Alta)) veredicto = "fail";
            else if (lista.Any(e => e.Estado is not (EstadoAgente.Ok or EstadoAgente.Omitido))) veredicto = "incompleto";
            else veredicto = "pass";

            return (finales, veredicto);
        }
    }
}
