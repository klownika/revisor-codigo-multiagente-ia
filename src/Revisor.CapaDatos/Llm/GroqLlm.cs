using System;
using System.Collections.Generic;
using System.Text;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Revisor.CapaDatos.Llm
{
    // Adaptador de RESPALDO: Groq (API compatible con OpenAI: /openai/v1/chat/completions).
    // Mismo contrato que GeminiLlm: los agentes no saben cuál de los dos les respondió.
    public class GroqLlm : AbstractLlm
    {
        private static readonly HttpClient http = new();
        private readonly string apiKey;
        private readonly string modelo;

        public GroqLlm(string apiKey, string modelo)
        {
            this.apiKey = apiKey;
            this.modelo = modelo;
        }

        public override string Nombre => "Groq";

        public override async Task<RespuestaLlm> Completar(string instruccionSistema, string contenidoUsuario, CancellationToken ct)
        {
            var cuerpo = new
            {
                model = modelo,
                temperature = 0,
                response_format = new { type = "json_object" },   // obliga a responder JSON (el prompt debe decir "JSON")
                messages = new[]
                {
                    new { role = "system", content = instruccionSistema },
                    new { role = "user", content = contenidoUsuario }
                }
            };

            using var peticion = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions")
            {
                Content = JsonContent.Create(cuerpo)
            };
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            using var respuesta = await http.SendAsync(peticion, ct);
            var json = await respuesta.Content.ReadAsStringAsync(ct);
            if (!respuesta.IsSuccessStatusCode)
                throw new HttpRequestException($"Groq respondió HTTP {(int)respuesta.StatusCode}.", null, respuesta.StatusCode);

            using var doc = JsonDocument.Parse(json);
            var texto = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
            var tokens = doc.RootElement.TryGetProperty("usage", out var uso) &&
                         uso.TryGetProperty("total_tokens", out var total) ? total.GetInt32() : 0;

            return new RespuestaLlm(texto, tokens, Nombre);
        }
    }
}