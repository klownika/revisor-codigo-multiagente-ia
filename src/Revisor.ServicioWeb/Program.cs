using System.Text.Json.Serialization;
using Revisor.CapaDatos.Fabricas;
using Revisor.CapaDatos.Llm;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios;
using Revisor.CapaNegocios.Agentes;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// Los enums viajan como TEXTO en el JSON ("estado": "Ok", "severidad": "Critica")
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 1. ABSTRACT FACTORY: elige la familia completa (Local | Demo | Produccion).
//    Los secretos (Gemini:ApiKey, Groq:ApiKey, Mongo:Conexion) van en user-secrets, NUNCA en appsettings.json.
var configInfra = new ConfiguracionInfraestructura(
    GeminiApiKey: config["Gemini:ApiKey"],
    GeminiModelo: config["Gemini:Modelo"] ?? "gemini-3.5-flash-lite",
    GroqApiKey: config["Groq:ApiKey"],
    GroqModelo: config["Groq:Modelo"] ?? "llama-3.3-70b-versatile",
    MongoConexion: config["Mongo:Conexion"],
    MongoBaseDatos: config["Mongo:BaseDatos"] ?? "revisor");
var fabrica = SelectorFabrica.Crear(config["Infraestructura:Fabrica"], configInfra);

AbstractLlm llm = fabrica.CrearLlm();     // falla AQUÍ (al arrancar) si falta un secreto
AbstractDAO dao = fabrica.CrearDAO();

// 2. Agentes: los 3 subagentes envueltos con decoradores + el agente principal
var logger = LoggerFactory.Create(b => b.AddConsole()).CreateLogger("Revisor.Agentes");
var subagentes = FabricaSubAgentes.Crear(
    llm, logger,
    TimeSpan.FromSeconds(config.GetValue<int>("Revision:SegundosLimitePorAgente", 30)),
    config.GetValue<int>("Revision:Reintentos", 1));
var principal = new AgentePrincipal(llm, TimeSpan.FromSeconds(config.GetValue<int>("Revision:SegundosLimitePrincipal", 20)));

// 3. Orquestador (Facade): lo único que conoce el controlador
builder.Services.AddSingleton(new Orquestador(subagentes, principal, dao, config.GetValue<int>("Revision:MaxCaracteres", 20000)));

// 4. CORS: permite que el front React (Vite, puerto 5173) llame a esta API
builder.Services.AddCors(o => o.AddPolicy("front", p => p
    .WithOrigins(config["Cors:OrigenFront"] ?? "http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.Logger.LogInformation("Familia {Familia} · LLM {Llm}", fabrica.Nombre, llm.Nombre);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("front");
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { ok = true, familia = fabrica.Nombre, llm = llm.Nombre }));

app.Run();