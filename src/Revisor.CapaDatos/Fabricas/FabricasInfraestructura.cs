using System;
using System.Collections.Generic;
using System.Text;
using Revisor.CapaDatos.Llm;
using Revisor.CapaDatos.Persistencia;

namespace Revisor.CapaDatos.Fabricas
{
    // Valores que necesitan las fábricas (Program.cs los llena desde appsettings.json + user-secrets).
    // Así CapaDatos no depende de IConfiguration.
    public record ConfiguracionInfraestructura(
        string? GeminiApiKey, string GeminiModelo,
        string? GroqApiKey, string GroqModelo,
        string? MongoConexion, string MongoBaseDatos)
    {
        // El ToString() automático de un record imprimiría las claves en un log: se reemplaza
        public override string ToString() => $"Gemini={Oculto(GeminiApiKey)}, Groq={Oculto(GroqApiKey)}, Mongo={Oculto(MongoConexion)}";
        private static string Oculto(string? s) => string.IsNullOrWhiteSpace(s) ? "(vacío)" : "***";
    }

    // Patrón ABSTRACT FACTORY: cada fábrica crea una FAMILIA coherente (un LLM + un DAO) que se usa junta.
    //   Local      = FakeLlm + memoria     → programar y testear sin internet ni claves
    //   Demo       = Gemini(+Groq) + memoria → mostrar la IA real sin depender de Mongo
    //   Produccion = Gemini(+Groq) + Mongo   → todo real (trazabilidad persistente, R8)
    public abstract class AbstractFabricaInfraestructura
    {
        protected readonly ConfiguracionInfraestructura config;

        protected AbstractFabricaInfraestructura(ConfiguracionInfraestructura config) { this.config = config; }

        public abstract string Nombre { get; }
        public abstract AbstractLlm CrearLlm();
        public abstract AbstractDAO CrearDAO();

        // Gemini es obligatorio en Demo y Produccion. Groq es OPCIONAL: si hay clave, se usa de respaldo.
        protected AbstractLlm CrearLlmReal()
        {
            if (string.IsNullOrWhiteSpace(config.GeminiApiKey))
                throw new InvalidOperationException(
                    $"La familia '{Nombre}' usa Gemini y falta el secreto Gemini:ApiKey (dotnet user-secrets set \"Gemini:ApiKey\" \"...\").");

            AbstractLlm gemini = new GeminiLlm(config.GeminiApiKey, config.GeminiModelo);
            if (string.IsNullOrWhiteSpace(config.GroqApiKey)) return gemini;
            return new LlmConRespaldo(gemini, new GroqLlm(config.GroqApiKey, config.GroqModelo));
        }

        protected AbstractDAO CrearMongo()
        {
            if (string.IsNullOrWhiteSpace(config.MongoConexion))
                throw new InvalidOperationException(
                    $"La familia '{Nombre}' usa MongoDB y falta el secreto Mongo:Conexion (dotnet user-secrets set \"Mongo:Conexion\" \"...\").");
            return new DAOMongo(ConexionMongo.dameInstancia(config.MongoConexion, config.MongoBaseDatos).BaseDatos);
        }
    }

    public class FabricaLocal : AbstractFabricaInfraestructura
    {
        public FabricaLocal(ConfiguracionInfraestructura c) : base(c) { }
        public override string Nombre => "Local";
        public override AbstractLlm CrearLlm() => new FakeLlm();
        public override AbstractDAO CrearDAO() => new DAOMemoria();
    }

    public class FabricaDemo : AbstractFabricaInfraestructura
    {
        public FabricaDemo(ConfiguracionInfraestructura c) : base(c) { }
        public override string Nombre => "Demo";
        public override AbstractLlm CrearLlm() => CrearLlmReal();
        public override AbstractDAO CrearDAO() => new DAOMemoria();   // ojo: se borra al reiniciar
    }

    public class FabricaProduccion : AbstractFabricaInfraestructura
    {
        public FabricaProduccion(ConfiguracionInfraestructura c) : base(c) { }
        public override string Nombre => "Produccion";
        public override AbstractLlm CrearLlm() => CrearLlmReal();
        public override AbstractDAO CrearDAO() => CrearMongo();
    }

    // Único lugar donde el texto de configuración (Infraestructura:Fabrica) se convierte en una fábrica
    public static class SelectorFabrica
    {
        public static AbstractFabricaInfraestructura Crear(string? nombre, ConfiguracionInfraestructura config) =>
            (nombre ?? "Local").Trim().ToLowerInvariant() switch
            {
                "local" => new FabricaLocal(config),
                "demo" => new FabricaDemo(config),
                "produccion" => new FabricaProduccion(config),
                _ => throw new ArgumentException($"Infraestructura:Fabrica = '{nombre}' no existe. Use Local, Demo o Produccion.")
            };
    }
}

