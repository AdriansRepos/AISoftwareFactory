using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using AISoftwareFactory.Models;

namespace AISoftwareFactory.Services;

public class RagEngine
{
    /// <summary>
    /// Snižujeme práh pro lepší záchyt česky psaných dotazů na anglický kód.
    /// </summary>
    private const float PrahPodobnosti = 0.15f;
    private readonly List<TextChunk> _ragBaze = [];
    private readonly Lock _lock = new();

    private static readonly string AppDataSlozka = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AISoftwareFactory"
    );

    private static readonly string IndexFilePath = Path.Combine(AppDataSlozka, "rag_index.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private static readonly HashSet<string> IgnorovaneSlozky = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", ".git", ".vs", "node_modules", "target", "packages", "TestResults", ".idea", ".vscode"
    };

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _ragBaze.Count;
            }
        }
    }

    public List<string> ZiskejSeznamVyindexovanychSlozek()
    {
        lock (_lock)
        {
            return _ragBaze
                .Where(c => !string.IsNullOrWhiteSpace(c.NázevSouboru))
                .Select(c => Path.GetDirectoryName(c.NázevSouboru))
                .Where(dir => !string.IsNullOrEmpty(dir))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()!;
        }
    }

    public void NactiIndexZDisku(Action<string> statusCallback)
    {
        try
        {
            if (File.Exists(IndexFilePath))
            {
                string json = File.ReadAllText(IndexFilePath);
                List<TextChunk>? nacteno = JsonSerializer.Deserialize<List<TextChunk>>(json);
                if (nacteno != null)
                {
                    lock (_lock)
                    {
                        _ragBaze.Clear();
                        _ragBaze.AddRange(nacteno);
                    }

                    statusCallback($"💾 Načten uložený index z disku: {nacteno.Count} chunků.");
                }
            }
            else
            {
                statusCallback("ℹ️ Uložený index nenalezen, databáze je prázdná.");
            }
        }
        catch (Exception ex)
        {
            statusCallback($"Chyba při načítání indexu: {ex.Message}");
        }
    }

    public void UlozIndexNaDisk()
    {
        try
        {
            Directory.CreateDirectory(AppDataSlozka);

            List<TextChunk> kopieBaze;
            lock (_lock)
            {
                kopieBaze = [.. _ragBaze];
            }

            string json = JsonSerializer.Serialize(kopieBaze, JsonOptions);
            File.WriteAllText(IndexFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Chyba při zápisu indexu: {ex.Message}");
        }
    }

    public async Task SpustIndexaciSlozekAsync(
        HttpClient client,
        List<string> slozky,
        bool vycistitBazi,
        Action<string> statusCallback,
        CancellationToken cancellationToken = default)
    {
        if (vycistitBazi)
        {
            lock (_lock)
            {
                _ragBaze.Clear();
            }

            UlozIndexNaDisk();
        }

        Dictionary<string, DateTime> znamyIndex;
        lock (_lock)
        {
            znamyIndex = _ragBaze
                .Where(c => !string.IsNullOrEmpty(c.NázevSouboru))
                .GroupBy(c => c.NázevSouboru, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.First().DatumZmeny,
                    StringComparer.OrdinalIgnoreCase
                );
        }

        int celkemZpracovanoSouboru = 0;
        int celkemNovychChunku = 0;
        int preskocenoNezmenenych = 0;
        string[] podchycenePripony = [".cs", ".rs", ".txt", ".md", ".json", ".pdf", ".docx", ".xlsx", ".xml", ".xaml"];

        try
        {
            for (int s = 0; s < slozky.Count; s++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string slozka = slozky[s];
                statusCallback($"🔍 [{s + 1}/{slozky.Count}] Skenuji: {Path.GetFileName(slozka)}...");

                List<string> soubory = await Task.Run(() => NajdiSouboryChytre(slozka, podchycenePripony), cancellationToken);
                celkemZpracovanoSouboru += soubory.Count;

                for (int i = 0; i < soubory.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string soubor = soubory[i];
                    FileInfo fileInfo = new(soubor);
                    if (!fileInfo.Exists || fileInfo.Length > 100 * 1024 * 1024)
                    {
                        continue;
                    }

                    DateTime casZmeny = fileInfo.LastWriteTimeUtc;

                    if (znamyIndex.TryGetValue(soubor, out DateTime ulozeneDatum))
                    {
                        if (Math.Abs((ulozeneDatum - casZmeny).TotalSeconds) < 2)
                        {
                            preskocenoNezmenenych++;
                            if (i % 200 == 0 || i == soubory.Count - 1)
                            {
                                statusCallback($"Kontrola [{s + 1}/{slozky.Count}]: {i + 1}/{soubory.Count} (Nezměněno: {preskocenoNezmenenych})");
                            }

                            continue;
                        }
                    }

                    lock (_lock)
                    {
                        _ragBaze.RemoveAll(chunk => chunk.NázevSouboru.Equals(soubor, StringComparison.OrdinalIgnoreCase));
                    }

                    string text = DocumentReader.NactiObsahSouboru(soubor);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    List<string> chunky = SekejText(text, 600, 100);
                    bool novyChunkPridan = false;

                    foreach (string chunkText in chunky)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        // OBOHACENÍ EMBEDDINGU: Do vektoru zahrneme i název a složku projektu
                        string slozkaProjektu = Path.GetFileName(Path.GetDirectoryName(soubor) ?? string.Empty);
                        string textProEmbedding = $"Projekt: {slozkaProjektu}\nSoubor: {Path.GetFileName(soubor)}\nCesta: {soubor}\n\nObsah:\n{chunkText}";

                        float[]? vector = await ZískejEmbeddingAsync(client, textProEmbedding, cancellationToken);
                        if (vector != null)
                        {
                            lock (_lock)
                            {
                                _ragBaze.Add(new TextChunk
                                {
                                    NázevSouboru = soubor,
                                    Obsah = chunkText,
                                    Vektor = vector,
                                    DatumZmeny = casZmeny
                                });
                            }

                            celkemNovychChunku++;
                            novyChunkPridan = true;
                        }
                    }

                    znamyIndex[soubor] = casZmeny;

                    if (novyChunkPridan && (i % 5 == 0 || i == soubory.Count - 1))
                    {
                        UlozIndexNaDisk();
                    }

                    if (i % 5 == 0 || i == soubory.Count - 1)
                    {
                        statusCallback($"Indexuji [{s + 1}/{slozky.Count}]: {i + 1}/{soubory.Count} (Nové chunky: {celkemNovychChunku})");
                    }
                }
            }

            UlozIndexNaDisk();
            statusCallback($"✅ Hotovo! Bleskově přeskočeno {preskocenoNezmenenych} nezměněných souborů. Celkem v bázi: {Count} chunků.");
        }
        catch (OperationCanceledException)
        {
            UlozIndexNaDisk();
            throw;
        }
    }

    public async Task<List<TextChunk>> VyhledejRelevantniChunkyAsync(HttpClient client, string dotaz)
    {
        List<TextChunk> mezipametiBaze;
        lock (_lock)
        {
            if (_ragBaze.Count == 0)
            {
                return [];
            }

            mezipametiBaze = [.. _ragBaze];
        }

        // 1. Sémantické vyhledávání přes bge-m3
        float[]? dotazVektor = await ZískejEmbeddingAsync(client, dotaz);
        List<(TextChunk Chunk, float Podobnost)> semantickeVysledky = [];

        if (dotazVektor != null)
        {
            semantickeVysledky = [.. mezipametiBaze
                .Where(c => c.Vektor != null && c.Vektor.Length == dotazVektor.Length)
                .Select(c => (Chunk: c, Podobnost: KosinovaPodobnost(dotazVektor, c.Vektor)))
                .Where(x => x.Podobnost > PrahPodobnosti)];
        }

        // 2. Textové/Klíčové záložní vyhledávání (pro přesné shody pojmů/souborů)
        string[] slova = dotaz.ToLower().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<(TextChunk Chunk, float Podobnost)> textoveShody = mezipametiBaze
            .Where(c => slova.Any(slovo =>
                c.NázevSouboru.Contains(slovo, StringComparison.CurrentCultureIgnoreCase) ||
                c.Obsah.Contains(slovo, StringComparison.CurrentCultureIgnoreCase)))
            .Select(c => (Chunk: c, Podobnost: 0.35f));

        // 3. Sloučení, odebrání duplicit a vybrání TOP 15 chunků pro velký kontext
        return [.. semantickeVysledky
            .Concat(textoveShody)
            .GroupBy(x => x.Chunk.NázevSouboru + x.Chunk.Obsah)
            .Select(g => g.OrderByDescending(x => x.Podobnost).First())
            .OrderByDescending(x => x.Podobnost)
            .Take(15)
            .Select(x => x.Chunk)];
    }

    private static List<string> NajdiSouboryChytre(string cílSložka, string[] povolenéPřípony)
    {
        List<string> vysledky = [];
        try
        {
            DirectoryInfo dirInfo = new(cílSložka);
            if (!dirInfo.Exists || IgnorovaneSlozky.Contains(dirInfo.Name))
            {
                return vysledky;
            }

            FileInfo[] files;
            try
            {
                files = dirInfo.GetFiles();
            }
            catch (UnauthorizedAccessException)
            {
                return vysledky;
            }

            foreach (FileInfo file in files)
            {
                if (povolenéPřípony.Contains(file.Extension.ToLowerInvariant()))
                {
                    vysledky.Add(file.FullName);
                }
            }

            DirectoryInfo[] subDirs;
            try
            {
                subDirs = dirInfo.GetDirectories();
            }
            catch (UnauthorizedAccessException)
            {
                return vysledky;
            }

            foreach (DirectoryInfo subDir in subDirs)
            {
                if (!IgnorovaneSlozky.Contains(subDir.Name))
                {
                    vysledky.AddRange(NajdiSouboryChytre(subDir.FullName, povolenéPřípony));
                }
            }
        }
        catch
        {
            // Ignorujeme nedostupné složky nebo chyby I/O při skenování
        }

        return vysledky;
    }

    private static async Task<float[]?> ZískejEmbeddingAsync(HttpClient client, string text, CancellationToken cancellationToken = default)
    {
        try
        {
            // ZMĚNA MODELU: Přecházíme na bge-m3 pro výrazně lepší práci s kódem a češtinou
            var requestData = new { model = "bge-m3", prompt = text };
            string jsonBody = JsonSerializer.Serialize(requestData);
            using StringContent content = new(jsonBody, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PostAsync("http://localhost:11434/api/embeddings", content, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                string json = await response.Content.ReadAsStringAsync(cancellationToken);
                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement.ArrayEnumerator embArray = doc.RootElement.GetProperty("embedding").EnumerateArray();
                return [.. embArray.Select(x => x.GetSingle())];
            }
        }
        catch
        {
            // Při výpadku embedding služby vrátíme null a vyhledávání doběhne textově
        }

        return null;
    }

    private static float KosinovaPodobnost(float[] v1, float[] v2)
    {
        if (v1 == null || v2 == null || v1.Length != v2.Length || v1.Length == 0)
        {
            return 0f;
        }

        float dot = 0.0f;
        float mag1 = 0.0f;
        float mag2 = 0.0f;
        for (int i = 0; i < v1.Length; i++)
        {
            dot += v1[i] * v2[i];
            mag1 += v1[i] * v1[i];
            mag2 += v2[i] * v2[i];
        }

        if (mag1 == 0 || mag2 == 0)
        {
            return 0f;
        }

        return dot / ((float)Math.Sqrt(mag1) * (float)Math.Sqrt(mag2));
    }

    private static List<string> SekejText(string text, int velikostChunku, int presah)
    {
        List<string> chunky = [];
        if (string.IsNullOrEmpty(text) || velikostChunku <= 0 || presah >= velikostChunku)
        {
            return chunky;
        }

        int i = 0;
        while (i < text.Length)
        {
            int delka = Math.Min(velikostChunku, text.Length - i);
            chunky.Add(text.Substring(i, delka));
            i += (velikostChunku - presah);
        }

        return chunky;
    }
}