using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Revisor.CapaDatos.Entidades;

namespace Revisor.CapaNegocios.Agentes
{
    // Patrón DECORATOR (mismo esquema que el Lab Vehiculo → Gps, AireAcondicionado...).
    // Cada decorador "envuelve" a un subagente y le agrega una capacidad SIN modificarlo:
    //   new DecoradorLog(new DecoradorTolerancia(new DecoradorTimeout(new DecoradorReintento(new AgenteSeguridad(llm)))))
    public abstract class AbstractDecoradorAgente : AbstractSubAgente
    {
        protected AbstractSubAgente miDecorado;

        protected AbstractDecoradorAgente(AbstractSubAgente agente) { miDecorado = agente; }

        public override string Nombre => miDecorado.Nombre;

        public override List<Hallazgo> AnalisisDeterminista(string codigo) => miDecorado.AnalisisDeterminista(codigo);

        public override Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct) =>
            miDecorado.Revisar(codigo, ct);
    }

    // Reintenta SOLO si el error es pasajero (R6):
    //   sí → JSON inválido, sin red, HTTP 429 (cuota por minuto) o 5xx (servidor caído/saturado)
    //   no → HTTP 400/401/403/404 (clave o modelo incorrectos: repetir no lo arregla, solo gasta tiempo)
    public class DecoradorReintento : AbstractDecoradorAgente
    {
        private readonly int maxIntentos;
        private readonly int esperaMs;

        public DecoradorReintento(AbstractSubAgente agente, int reintentos = 1, int esperaMs = 1000) : base(agente)
        {
            maxIntentos = reintentos + 1;
            this.esperaMs = esperaMs;
        }

        public static bool EsPasajero(Exception ex) => ex switch
        {
            FormatException or JsonException => true,
            HttpRequestException { StatusCode: null } => true,                                    // sin red
            HttpRequestException { StatusCode: { } codigo } => (int)codigo == 429 || (int)codigo >= 500,
            _ => false
        };

        public override async Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            for (int intento = 1; ; intento++)
            {
                try
                {
                    var resultado = await base.Revisar(codigo, ct);
                    resultado.Intentos = intento;
                    return resultado;
                }
                catch (Exception ex) when (intento < maxIntentos && EsPasajero(ex))
                {
                    await Task.Delay(esperaMs * intento, ct);   // 1 s, 2 s... para no saturar al LLM
                }
            }
        }
    }

    // Corta al subagente si supera el tiempo límite (R6)
    public class DecoradorTimeout : AbstractDecoradorAgente
    {
        private readonly TimeSpan limite;

        public DecoradorTimeout(AbstractSubAgente agente, TimeSpan limite) : base(agente) { this.limite = limite; }

        public override async Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(limite);
            return await base.Revisar(codigo, cts.Token).WaitAsync(limite, ct);
        }
    }

    // Convierte cualquier error en una ejecución "Fallido"/"TiempoAgotado" y CONSERVA lo que encontró el regex.
    // REGLA DE NEGOCIO: si el LLM falla, lo determinista NO se pierde (un secreto detectado sigue contando).
    public class DecoradorTolerancia : AbstractDecoradorAgente
    {
        public DecoradorTolerancia(AbstractSubAgente agente) : base(agente) { }

        public override async Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            try
            {
                return await base.Revisar(codigo, ct);
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
            {
                return Fallo(codigo, EstadoAgente.TiempoAgotado, "Superó el tiempo límite.");
            }
            catch (Exception ex)
            {
                return Fallo(codigo, EstadoAgente.Fallido, $"Falló el LLM: {ex.Message}");
            }
        }

        private EjecucionAgente Fallo(string codigo, EstadoAgente estado, string error) => new()
        {
            Agente = Nombre,
            Estado = estado,
            Error = error,
            Hallazgos = AnalisisDeterminista(codigo)
        };
    }

    // Mide el tiempo y deja registro (observabilidad, R8)
    public class DecoradorLog : AbstractDecoradorAgente
    {
        private readonly ILogger logger;

        public DecoradorLog(AbstractSubAgente agente, ILogger logger) : base(agente) { this.logger = logger; }

        public override async Task<EjecucionAgente> Revisar(string codigo, CancellationToken ct)
        {
            var reloj = Stopwatch.StartNew();
            var resultado = await base.Revisar(codigo, ct);
            resultado.DuracionMs = reloj.ElapsedMilliseconds;

            logger.LogInformation("Agente {Agente}: {Estado} en {Ms} ms vía {Proveedor}, {Tokens} tokens, {Hallazgos} hallazgos, error={Error}",
                resultado.Agente, resultado.Estado, resultado.DuracionMs, resultado.ProveedorLlm, resultado.Tokens,
                resultado.Hallazgos.Count, resultado.Error);
            return resultado;
        }
    }
}

namespace Revisor.CapaNegocios.Agentes
{
    internal class Decoradores
    {
    }
}
