using System;
using System.Collections.Generic;
using System.Net.Http.Json;
using System.Text.Json;

namespace Revisor.CapaDatos.Llm
{
    // Adaptador PRINCIPAL: API REST de Google Gemini (generateContent), sin librerías extra.
    public class GeminiLlm : AbstractLlm
    {
        private static readonly HttpClient http = new();
        private readonly string apiKey;
        private readonly string modelo;

        public GeminiLlm(string apiKey, string modelo)
        {
            this.apiKey = apiKey;
            this.modelo = modelo;
        }

        public override string Nombre => "Gemini";

        public override async Task<RespuestaLlm> Completar(string instruccionSistema, string contenidoUsuario, CancellationToken ct)
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{modelo}:generateContent";
            var cuerpo = new
            {
                system_instruction = new { parts = new[] { new { text = instruccionSistema } } },
                contents = new[] { new { role = "user", parts = new[] { new { text = contenidoUsuario } } } },
                generationConfig = new { temperature = 0, responseMimeType = "application/json" }
            };

            using var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(cuerpo) };
            peticion.Headers.Add("x-goog-api-key", apiKey);

            using var respuesta = await http.SendAsync(peticion, ct);
            var json = await respuesta.Content.ReadAsStringAsync(ct);
            if (!respuesta.IsSuccessStatusCode)
                // Mensaje CORTO (sin el cuerpo, que puede traer datos internos); el código HTTP decide si se reintenta
                throw new HttpRequestException($"Gemini respondió HTTP {(int)respuesta.StatusCode}.", null, respuesta.StatusCode);

            using var doc = JsonDocument.Parse(json);
            var texto = doc.RootElement.GetProperty("candidates")[0]
                .GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString() ?? "";
            var tokens = doc.RootElement.TryGetProperty("usageMetadata", out var uso) &&
                         uso.TryGetProperty("totalTokenCount", out var total) ? total.GetInt32() : 0;

            return new RespuestaLlm(texto, tokens, Nombre);
        }
    }
}