using System.IO;
using System.Text;
using AISoftwareFactory.Models;

namespace AISoftwareFactory.Services;

public class WorkspaceService
{
    private static readonly string BackupRootSlozka = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AISoftwareFactory",
        "Backups"
    );

    private const int MaxPocetZalohNaSoubor = 3;

    private static readonly HashSet<string> IgnorovaneSlozky = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", ".git", ".vs", "node_modules", "target", "packages", "TestResults", ".idea", ".vscode"
    };

    private static readonly string[] PodporovanePripony =
    [
        ".cs", ".xaml", ".csproj", ".sln", ".json", ".xml", ".md", ".txt", ".config", ".editorconfig"
    ];

    public static WorkspaceInfo NactiPracovniProstor(string korenovaCesta)
    {
        if (string.IsNullOrWhiteSpace(korenovaCesta) || !Directory.Exists(korenovaCesta))
        {
            throw new DirectoryNotFoundException($"Vybraná složka pracovního prostoru neexistuje: {korenovaCesta}");
        }

        string normalizovanyKoren = Path.GetFullPath(korenovaCesta).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        List<string> relativniCesty = [];

        ProhledejSlozku(normalizovanyKoren, normalizovanyKoren, relativniCesty);
        relativniCesty.Sort(StringComparer.OrdinalIgnoreCase);

        string? editorConfigObsah = NajdiANactiEditorConfig(normalizovanyKoren);

        return new WorkspaceInfo
        {
            KorenovaCesta = normalizovanyKoren,
            NazevProjektu = ZiskejNazevProjektu(normalizovanyKoren),
            RelativniCestySouboru = relativniCesty,
            ObsahEditorConfig = editorConfigObsah
        };
    }

    public static string NactiSoubor(WorkspaceInfo workspace, string relativniCesta)
    {
        string plnaCesta = ZiskejBezpecnouCestu(workspace, relativniCesta);
        if (!File.Exists(plnaCesta))
        {
            throw new FileNotFoundException($"Soubor v pracovním prostoru nebyl nalezen: {relativniCesta}", plnaCesta);
        }

        return File.ReadAllText(plnaCesta, Encoding.UTF8);
    }

    public static string UlozSouborBezpecne(WorkspaceInfo workspace, string relativniCesta, string novyObsah)
    {
        string plnaCesta = ZiskejBezpecnouCestu(workspace, relativniCesta);
        string? cilovyAdresar = Path.GetDirectoryName(plnaCesta);

        if (!string.IsNullOrEmpty(cilovyAdresar) && !Directory.Exists(cilovyAdresar))
        {
            Directory.CreateDirectory(cilovyAdresar);
        }

        string? cestaZalohy = null;
        if (File.Exists(plnaCesta))
        {
            string normalizovanaRelativniCesta = relativniCesta
                .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);

            string nazevSouboru = Path.GetFileName(plnaCesta);
            string klicSouboru = normalizovanaRelativniCesta.Replace(Path.DirectorySeparatorChar, '_');
            string zalohaSlozkaSouboru = Path.Combine(BackupRootSlozka, workspace.NazevProjektu, klicSouboru);
            Directory.CreateDirectory(zalohaSlozkaSouboru);

            string casoveRazitko = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string verzeSlozka = Path.Combine(zalohaSlozkaSouboru, casoveRazitko);
            Directory.CreateDirectory(verzeSlozka);

            cestaZalohy = Path.Combine(verzeSlozka, nazevSouboru);
            File.Copy(plnaCesta, cestaZalohy, overwrite: true);

            PromazStareZalohy(zalohaSlozkaSouboru, MaxPocetZalohNaSoubor);
        }

        File.WriteAllText(plnaCesta, novyObsah, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return cestaZalohy ?? string.Empty;
    }

    private static void PromazStareZalohy(string zalohaSlozkaSouboru, int maxPocet)
    {
        if (!Directory.Exists(zalohaSlozkaSouboru) || maxPocet <= 0)
        {
            return;
        }

        List<DirectoryInfo> verzeSlozky = [.. new DirectoryInfo(zalohaSlozkaSouboru)
            .GetDirectories()
            .OrderByDescending(d => d.Name, StringComparer.Ordinal)];

        foreach (DirectoryInfo starsiVerze in verzeSlozky.Skip(maxPocet))
        {
            try
            {
                starsiVerze.Delete(recursive: true);
            }
            catch
            {
                // Ignorujeme případný zámek souboru při úklidu starých záloh
            }
        }
    }

    private static string ZiskejBezpecnouCestu(WorkspaceInfo workspace, string relativniCesta)
    {
        if (!workspace.JePlatny)
        {
            throw new InvalidOperationException("Není načten žádný platný pracovní prostor.");
        }

        if (string.IsNullOrWhiteSpace(relativniCesta))
        {
            throw new ArgumentException("Relativní cesta k souboru nesmí být prázdná.", nameof(relativniCesta));
        }

        string koren = Path.GetFullPath(workspace.KorenovaCesta).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string korenSPodtrzikem = koren + Path.DirectorySeparatorChar;
        string kombinovanaCesta = Path.GetFullPath(Path.Combine(koren, relativniCesta));

        if (!kombinovanaCesta.StartsWith(korenSPodtrzikem, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(kombinovanaCesta, koren, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException($"Přístup mimo pracovní prostor je zakázán: {relativniCesta}");
        }

        return kombinovanaCesta;
    }

    private static void ProhledejSlozku(string aktualniSlozka, string korenovaSlozka, List<string> vysledky)
    {
        DirectoryInfo dirInfo = new(aktualniSlozka);
        if (!dirInfo.Exists)
        {
            return;
        }

        FileInfo[] soubory;
        try
        {
            soubory = dirInfo.GetFiles();
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        foreach (FileInfo soubor in soubory)
        {
            if (!PodporovanePripony.Contains(soubor.Extension, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            string relativni = Path.GetRelativePath(korenovaSlozka, soubor.FullName);
            vysledky.Add(relativni);
        }

        DirectoryInfo[] podslozky;
        try
        {
            podslozky = dirInfo.GetDirectories();
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        foreach (DirectoryInfo podslozka in podslozky)
        {
            if (IgnorovaneSlozky.Contains(podslozka.Name))
            {
                continue;
            }

            ProhledejSlozku(podslozka.FullName, korenovaSlozka, vysledky);
        }
    }

    private static string? NajdiANactiEditorConfig(string korenovaSlozka)
    {
        string lokalniEditorConfig = Path.Combine(korenovaSlozka, ".editorconfig");
        if (File.Exists(lokalniEditorConfig))
        {
            return File.ReadAllText(lokalniEditorConfig, Encoding.UTF8);
        }

        string? rodic = Directory.GetParent(korenovaSlozka)?.FullName;
        if (!string.IsNullOrEmpty(rodic))
        {
            string rodicovskyEditorConfig = Path.Combine(rodic, ".editorconfig");
            if (File.Exists(rodicovskyEditorConfig))
            {
                return File.ReadAllText(rodicovskyEditorConfig, Encoding.UTF8);
            }
        }

        return null;
    }

    private static string ZiskejNazevProjektu(string korenovaSlozka)
    {
        string? slnSoubor = Directory.GetFiles(korenovaSlozka, "*.sln", SearchOption.TopDirectoryOnly).FirstOrDefault();
        if (!string.IsNullOrEmpty(slnSoubor))
        {
            return Path.GetFileNameWithoutExtension(slnSoubor);
        }

        string? csprojSoubor = Directory.GetFiles(korenovaSlozka, "*.csproj", SearchOption.AllDirectories)
            .FirstOrDefault(c => !IgnorovaneSlozky.Any(ign => c.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(ign, StringComparer.OrdinalIgnoreCase)));

        if (!string.IsNullOrEmpty(csprojSoubor))
        {
            return Path.GetFileNameWithoutExtension(csprojSoubor);
        }

        return Path.GetFileName(korenovaSlozka);
    }
}