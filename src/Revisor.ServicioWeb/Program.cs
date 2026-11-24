using Revisor.CapaDatos.Llm;
using Revisor.CapaDatos.Persistencia;
using Revisor.CapaNegocios;
using Revisor.CapaNegocios.Agentes;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 1. LLM: "Fake" para desarrollar gratis, "Gemini" para usar el real
//    (la API key va en user-secrets, NUNCA en appsettings.json)
AbstractLlm llm = config["Llm:Proveedor"] == "Gemini"
    ? new GeminiLlm(config["Gemini:ApiKey"] ?? throw new Exception("Falta Gemini:ApiKey"), config["Llm:Modelo"]!)
    : new FakeLlm();

// 2. Persistencia: si hay cadena de conexión usa Mongo; si no, guarda en memoria
var cadenaMongo = config["Mongo:Conexion"];
AbstractDAO dao = string.IsNullOrWhiteSpace(cadenaMongo)
    ? new DAOMemoria()
    : new DAOMongo(ConexionMongo.dameInstancia(cadenaMongo, config["Mongo:BaseDatos"]!).BaseDatos);

// 3. Orquestador con los 3 subagentes
var subagentes = new List<AbstractSubAgente>
{
    new AgenteCalidad(llm),
    new AgenteSeguridad(llm),
    new AgentePruebas(llm)
};

builder.Services.AddSingleton(new Orquestador(
    subagentes,
    dao,
    config.GetValue<int>("Revision:MaxCaracteres"),
    config.GetValue<int>("Revision:SegundosLimitePorAgente"),
    config.GetValue<int>("Revision:Reintentos")));



var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
