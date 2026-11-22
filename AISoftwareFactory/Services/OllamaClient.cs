using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AISoftwareFactory.Models;

namespace AISoftwareFactory.Services;

public class OllamaClient
{
    public static async Task<List<string>> NactiDostupneModelyAsync(HttpClient client)
    {
        List<string> seznamModelu = [];
        try
        {
            HttpResponseMessage response = await client.GetAsync("http://localhost:11434/api/tags");
            if (response.IsSuccessStatusCode)
            {
                string json = await response.Content.ReadAsStringAsync();
                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement models = doc.RootElement.GetProperty("models");
                foreach (JsonElement model in models.EnumerateArray())
                {
                    string modelName = model.GetProperty("name").GetString() ?? string.Empty;

                    if (modelName.Contains("embed", StringComparison.OrdinalIgnoreCase) ||
                        modelName.Contains("nomic", StringComparison.OrdinalIgnoreCase) ||
                        modelName.Contains("bge", StringComparison.OrdinalIgnoreCase) ||
                        modelName.Contains("mxbai", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    seznamModelu.Add(modelName);
                }
            }
        }
        catch
        {
            // Při nedostupnosti Ollama API vrátíme záložní model níže
        }

        if (seznamModelu.Count == 0)
        {
            seznamModelu.Add("qwen2.5-coder:7b");
        }

        return seznamModelu;
    }

    public static async Task PosliDotazStreamovaneAsync(
        HttpClient client,
        string model,
        List<OllamaMessage> historie,
        Action<string> chunkCallback,
        bool mameRagKontext,
        string? vlastniSystemovyPrompt = null)
    {
        string systemovyPrompt = !string.IsNullOrWhiteSpace(vlastniSystemovyPrompt)
            ? vlastniSystemovyPrompt
            : mameRagKontext
                ? """
                    [JAZYKOVÁ PRAVIDLA]
                    - Tvým jediným jazykem je ČEŠTINA. Všechny odpovědi, vysvětlení a komentáře piš výhradně v čisté, gramaticky správné češtině.
                    - Je PŘÍSNĚ ZAKÁZÁNO míchat do češtiny cizí slova (kromě klíčových slov programovacího jazyka a názvů proměnných/funkcí, které zůstávají v angličtině).

                    [PRAVIDLA PRO PRÁCI S PŘIPOJENÝM KÓDEM]
                    - Níže v konverzaci dostaneš úryvky kódu/textu z uživatelovy vlastní databáze (RAG kontext).
                    - MUSÍŠ použít přesně tuto syntaxi, tyto názvy proměnných a tuto logiku BEZE ZMĚNY. Je zakázáno kód svévolně přepisovat podle obecných vzorů z internetu (např. měnit ReadKey na ReadLine, upravovat podmínky cyklů, přejmenovávat proměnné).
                    - Pokud v kódu najdeš chybu, popiš ji na místě, v původním kódu uživatele – neopravuj ho tichým přepsáním na jiný vzor.
                    - Uveď, ze kterého zdrojového souboru odpověď čerpáš.
                    """
                : """
                    [JAZYKOVÁ PRAVIDLA]
                    - Tvým jediným jazykem je ČEŠTINA. Všechny odpovědi, vysvětlení a komentáře piš výhradně v čisté, gramaticky správné češtině.
                    - Je PŘÍSNĚ ZAKÁZÁNO míchat do češtiny cizí slova (kromě klíčových slov programovacího jazyka a názvů proměnných/funkcí, které zůstávají v angličtině).

                    [PRAVIDLO PRO CHYBĚJÍCÍ KONTEXT]
                    - V uživatelově databázi (RAG) NEBYL nalezen žádný relevantní materiál k tomuto dotazu.
                    - Na úplný začátek své odpovědi napiš přesně text: [Mimo databázi] (bez uvozovek), a teprve pak pokračuj odpovědí z obecné znalosti.
                    - Nikdy nepředstírej, že odpověď pochází z uživatelovy databáze, pokud tomu tak není.
                    """;

        var requestData = new
        {
            model,
            messages = historie,
            system = systemovyPrompt,
            options = new
            {
                temperature = 0.0f,
                top_p = 0.5f
            },
            stream = true
        };

        string jsonBody = JsonSerializer.Serialize(requestData);
        using HttpRequestMessage request = new(HttpMethod.Post, "http://localhost:11434/api/chat")
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        if (response.IsSuccessStatusCode)
        {
            using Stream stream = await response.Content.ReadAsStreamAsync();
            using StreamReader reader = new(stream);
            while (!reader.EndOfStream)
            {
                string? line = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                using JsonDocument doc = JsonDocument.Parse(line);
                if (doc.RootElement.TryGetProperty("message", out JsonElement msgElement) &&
                    msgElement.TryGetProperty("content", out JsonElement contentElement))
                {
                    string chunk = contentElement.GetString() ?? string.Empty;
                    chunkCallback(chunk);
                }
            }
        }
        else
        {
            chunkCallback($"\n[Chyba API: {response.StatusCode}]");
        }
    }
}