using AISoftwareFactory.Models;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AISoftwareFactory.Services;

public class FactoryRoleModels
{
    public string SefModel { get; set; } = "qwen2.5:7b";
    public string JazykModel { get; set; } = "gemma2:9b";
    public string ZalohaModel { get; set; } = "mistral:latest";
    public string KoderModel { get; set; } = "qwen2.5-coder:7b";
    public string TesterModel { get; set; } = "qwen2.5-coder:7b";
    public string VizualModel { get; set; } = "llava:latest";
}

public class FactoryOrchestrator
{
    private static readonly JsonSerializerOptions JsonVystupniNastaveni = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private static readonly HashSet<string> KlicovaSlovaCSharp = new(StringComparer.Ordinal)
    {
        "if", "else", "for", "foreach", "while", "do", "switch", "case", "return", "break", "continue",
        "try", "catch", "finally", "throw", "new", "var", "int", "string", "bool", "double", "float",
        "decimal", "char", "byte", "long", "short", "object", "void", "public", "private", "internal",
        "protected", "static", "readonly", "const", "async", "await", "using", "namespace", "class",
        "struct", "record", "enum", "interface", "true", "false", "null", "this", "base", "in", "out",
        "ref", "is", "as", "nameof", "typeof", "sizeof", "default", "where", "select", "from", "orderby"
    };

    public static async Task<FactoryPlans> VytvorPlanAsync(
        HttpClient client,
        string model,
        WorkspaceInfo workspace,
        string zadani,
        Action<string>? prubehCallback = null)
    {
        if (!workspace.JePlatny)
        {
            throw new InvalidOperationException("Není načten platný pracovní prostor pro tvorbu plánu.");
        }

        StringBuilder kontextBuilder = new();
        kontextBuilder.AppendLine($"Projekt: {workspace.NazevProjektu}");
        kontextBuilder.AppendLine($"Kořenová složka: {workspace.KorenovaCesta}");
        kontextBuilder.AppendLine("Dostupné soubory v projektu:");
        foreach (string soubor in workspace.RelativniCestySouboru.Take(200))
        {
            kontextBuilder.AppendLine($"- {soubor}");
        }

        if (!string.IsNullOrWhiteSpace(workspace.ObsahEditorConfig))
        {
            kontextBuilder.AppendLine();
            kontextBuilder.AppendLine("Pravidla stylu projektu (.editorconfig):");
            kontextBuilder.AppendLine(workspace.ObsahEditorConfig);
        }

        string uzivatelskyPrompt = $$"""
            Zadání pro AI Software Factory:
            {{{zadani}}}

            {{{kontextBuilder}}}

            REŽIM RLHF, TVRDÝCH ZÁKAZŮ A GRAMATICKÉ ČEŠTINY — POUZE ANALÝZA A PLÁN (BEZ GENEROVÁNÍ KÓDU):
            - Uplatňuj přísný RLHF režim: jakýkoli výmysl, halucinace, cizí doména, zbytečný zásah do existující logiky, zmatený pojem nebo vymyšlený soubor je KRITICKÉ SELHÁNÍ s maximální penalizací. Nejvyšší odměnu má přesný, minimální, věcně správný a gramaticky bezchybný plán opřený výhradně o reálný projekt.
            - TVRDĚ ZAKÁZÁNO v této fázi vypisovat upravený C# kód, kódové bloky ```csharp nebo celé tělo metody. Vrať POUZE plánovací JSON se shrnutím analýzy a seznamem kroků.
            1. V "Kroky" používej POUZE existující relativní cesty ze seznamu "Dostupné soubory v projektu" pro úpravy stávajících souborů. Akci "Vytvorit" smíš použít POUZE tehdy, když vytvoření nového souboru výslovně vyplývá ze zadání a daná funkčnost v žádném existujícím souboru projektu neexistuje.
            2. Pokud zadání zmiňuje soubor, který v projektu neexistuje nebo se hledaná logika nachází v jiném souboru, MUSÍŠ to výslovně uvést v "ShrnutiAnalyzy": uveď přesný název/cestu ze zadání (včetně toho, že v projektu chybí nebo neodpovídá) A zároveň uveď přesný název a relativní cestu skutečného souboru v projektu.
            3. ZAKÁZÁNO plánovat přesouvání existující logiky, přejmenovávání veřejných/interních/privátních metod nebo přepisování celých tříd bez výslovného požadavku v zadání.
            4. ZAKÁZÁNO plánovat cizí prvky, domény nebo zástupné stuby, které nejsou v načteném projektu a zadání.
            5. ZAKÁZÁNO přebírat z jiných souborů nebo cizích kontextů prvky, které odporují reálnému kódu projektu nebo zadání.
            6. GRAMATIKA A TERMINOLOGIE V ČEŠTINĚ: Všechny texty v "ShrnutiAnalyzy" i "Popis" MUSÍ být napsány gramaticky správnou, srozumitelnou a věcně přesnou češtinou (správné rody, shoda podmětu s přísudkem, bez překlepů a bez záměny pojmů).
            7. ZAKÁZÁNO vymýšlet si neexistující soubory jako záchranné řešení, když úkol lze splnit v existujícím souboru.
            8. Kdekoliv to jde, cíl kroku zúž na konkrétní metodu (např. uveď přesný název metody se závorkami) nebo blok místo přepisování celého souboru.

            Vytvoř strukturovaný plán úprav po jednotlivých souborech.
            Odpověz POUZE platným JSON objektem v tomto tvaru:
            {
              "ShrnutiAnalyzy": "stručné, gramaticky správné shrnutí analýzy, korekce názvů souborů a rizik",
              "Kroky": [
                {
                  "Poradi": 1,
                  "CilovySoubor": "relativni/cesta/k/souboru.cs",
                  "Akce": "Upravit nebo Vytvorit",
                  "Popis": "co konkrétně se má v souboru změnit"
                }
              ]
            }
            """;

        List<OllamaMessage> zpravy =
        [
            new OllamaMessage { Role = "user", Content = uzivatelskyPrompt }
        ];

        StringBuilder odpoved = new();
        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            model,
            zpravy,
            chunk =>
            {
                odpoved.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: false,
            vlastniSystemovyPrompt: "Jsi architekt a plánovač projektu v C#. V této fázi NEGENERUJ C# kód ani kódové bloky. Odpovídej výhradně česky a vracej pouze čistý JSON plán podle zadání."
        );

        return ZpracujPlanZTextu(odpoved.ToString(), zadani, workspace);
    }

    public static async Task<string> VygenerujObsahSouboruAsync(
        HttpClient client,
        string model,
        WorkspaceInfo workspace,
        WorkspaceService workspaceService,
        FactorySteps krok,
        Action<string>? prubehCallback = null,
        string? jazykovePokyny = null,
        string? zadaniOdSefa = null)
    {
        if (!workspace.JePlatny)
        {
            throw new InvalidOperationException("Není načten platný pracovní prostor.");
        }

        string? stavajiciObsah = null;
        try
        {
            stavajiciObsah = WorkspaceService.NactiSoubor(workspace, krok.CilovySoubor);
        }
        catch (FileNotFoundException)
        {
            stavajiciObsah = null;
        }

        StringBuilder promptBuilder = new();
        promptBuilder.AppendLine($"Projekt: {workspace.NazevProjektu}");
        promptBuilder.AppendLine($"Cílový soubor: {krok.CilovySoubor}");
        promptBuilder.AppendLine($"Požadovaná akce: {krok.Akce}");
        promptBuilder.AppendLine($"Popis kroku: {krok.Popis}");

        if (!string.IsNullOrWhiteSpace(zadaniOdSefa))
        {
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Zadání a instrukce od šéfa:");
            promptBuilder.AppendLine(zadaniOdSefa);
        }

        if (!string.IsNullOrWhiteSpace(jazykovePokyny))
        {
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Jazykové a terminologické pokyny:");
            promptBuilder.AppendLine(jazykovePokyny);
        }

        if (!string.IsNullOrWhiteSpace(workspace.ObsahEditorConfig))
        {
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Dodržuj tato pravidla .editorconfig:");
            promptBuilder.AppendLine(workspace.ObsahEditorConfig);
        }

        string? cilovaMetoda = ExtrahujNazevCiloveMetody(krok.Popis);
        string? puvodniMetoda = !string.IsNullOrWhiteSpace(stavajiciObsah) && !string.IsNullOrWhiteSpace(cilovaMetoda)
            ? ExtrahujBlokMetody(stavajiciObsah, cilovaMetoda)
            : null;

        if (stavajiciObsah != null && !string.IsNullOrWhiteSpace(puvodniMetoda))
        {
            List<string> povinnaVolani = ExtrahujVolaniMetod(puvodniMetoda, cilovaMetoda!);
            List<string> povinneIdentifikatory = ExtrahujIdentifikatory(puvodniMetoda);

            promptBuilder.AppendLine();
            promptBuilder.AppendLine($"Cílová metoda k úpravě: {cilovaMetoda}");
            promptBuilder.AppendLine("Aktuální kód POUZE této cílové metody:");
            promptBuilder.AppendLine("```csharp");
            promptBuilder.AppendLine(puvodniMetoda);
            promptBuilder.AppendLine("```");

            if (povinnaVolani.Count > 0)
            {
                promptBuilder.AppendLine();
                promptBuilder.AppendLine($"Existující volání metod uvnitř {cilovaMetoda} (NESMÍ zmizet, pokud zadání výslovně nenařizuje jejich smazání): {string.Join(", ", povinnaVolani)}");
            }

            if (povinneIdentifikatory.Count > 0)
            {
                promptBuilder.AppendLine($"Existující názvy proměnných, polí a identifikátorů v metodě (ZACHOVEJ přesně bez přejmenování): {string.Join(", ", povinneIdentifikatory.Take(35))}");
            }

            promptBuilder.AppendLine();
            promptBuilder.AppendLine("REŽIM RLHF — POUZE ÚPRAVA VYBRANÉ METODY (BEZ CELÉHO SOUBORU):");
            promptBuilder.AppendLine("- Vrať POUZE upravenou metodu přesně podle 'Popis kroku'. TVRDĚ ZAKÁZÁNO vracet celý soubor, namespace, deklaraci třídy, jinou metodu nebo kostru souboru.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ přejmenovávat třídu, měnit namespace, vymýšlet neexistující metody nebo měnit názvy existujících proměnných a polí v aktuálním kódu.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ mazat existující volání metod, funkční větve, podmínky nebo ošetření vstupů, pokud to zadání výslovně nepožaduje.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ vkládat zástupné komentáře ('// ...', '// zbytek...', '// TODO') nebo vynechávat implementaci.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ vracet omluvy, vysvětlování nebo otázky místo upraveného kódu.");
            promptBuilder.AppendLine("- GRAMATIKA A TERMINOLOGIE V ČEŠTINĚ: Veškeré výpisy, hlášky a komentáře MUSÍ být gramaticky správné, spisovné/srozumitelné, se správnými rody, shodou podmětu s přísudkem, bez překlepů, bez záměny pojmů a bez míchání vykání s tykáním.");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Vrať POUZE upravenou metodu uvnitř jednoho kódového bloku (```csharp). Žádný okolní text ani zbytek souboru.");
        }
        else if (stavajiciObsah != null)
        {
            List<string> existujiciMetody = ExtrahujDeklaraceMetod(stavajiciObsah);
            List<string> existujiciPole = ExtrahujIdentifikatory(stavajiciObsah);

            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Aktuální obsah souboru (pouze pro kontext):");
            promptBuilder.AppendLine("```csharp");
            promptBuilder.AppendLine(stavajiciObsah);
            promptBuilder.AppendLine("```");

            if (existujiciMetody.Count > 0)
            {
                promptBuilder.AppendLine();
                promptBuilder.AppendLine($"Existující metody v souboru (NESMÍ zmizet ani být přejmenovány): {string.Join(", ", existujiciMetody)}");
            }

            if (existujiciPole.Count > 0)
            {
                promptBuilder.AppendLine($"Existující identifikátory v souboru (ZACHOVEJ přesné názvy): {string.Join(", ", existujiciPole.Take(40))}");
            }

            promptBuilder.AppendLine();
            promptBuilder.AppendLine("REŽIM RLHF — POUZE POŽADOVANÝ PŘÍRŮSTEK / ÚPRAVA:");
            promptBuilder.AppendLine("- Vrať POUZE ten konkrétní úsek, metodu nebo doplněk, který má být přidán nebo upraven podle 'Popis kroku'. TVRDĚ ZAKÁZÁNO generovat zbytečně celý soubor nebo přepisovat nedotčené části.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ přejmenovávat třídu, měnit namespace, mazat existující metody nebo vymýšlet nové cizí metody mimo zadání.");
            promptBuilder.AppendLine("- Zachovej podpisy metod, názvy proměnných i logiku, které nejsou předmětem 'Popis kroku'.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ vkládat zástupné komentáře ('// ...', '// zbytek...', '// TODO') nebo zkrácené kostry třídy.");
            promptBuilder.AppendLine("- TVRDÝ ZÁKAZ vracet omluvy, vysvětlování nebo otázky místo kódu.");
            promptBuilder.AppendLine("- GRAMATIKA A TERMINOLOGIE V ČEŠTINĚ: Veškeré výpisy, hlášky a komentáře MUSÍ být gramaticky správné, spisovné/srozumitelné, se správnými rody, shodou podmětu s přísudkem, bez překlepů, bez záměny pojmů a bez míchání vykání s tykáním.");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Vrať POUZE požadovaný kód uvnitř jednoho kódového bloku (```csharp). Nedělej zkrácené výpustky celého souboru.");
        }
        else
        {
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Cílový soubor zatím neexistuje – navrhni POUZE požadovaný kód v souladu s konvencemi projektu.");
            promptBuilder.AppendLine("REŽIM RLHF — STRIKTNÍ ZÁKAZ HALUCINACÍ A GRAMATICKÁ ČEŠTINA:");
            promptBuilder.AppendLine("- Nesmíš vymýšlet cizí domény, neexistující třídy, cizí proměnné ani zástupné prázdné metody ('// ...').");
            promptBuilder.AppendLine("- Všechny české texty, hlášky a komentáře musí být gramaticky správné, konzistentní a věcně přesné.");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Vrať požadovaný kód uvnitř jednoho kódového bloku (```csharp).");
        }

        List<OllamaMessage> zpravy =
        [
            new OllamaMessage { Role = "user", Content = promptBuilder.ToString() }
        ];

        StringBuilder odpoved = new();
        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            model,
            zpravy,
            chunk =>
            {
                odpoved.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: stavajiciObsah != null,
            vlastniSystemovyPrompt: "Jsi přesný C# vývojář. Vracej výhradně čistý C# kód bez zástupných komentářů '// ...', bez přejmenovávání proměnných a bez mazání existujících metod či volání."
        );

        string vygenerovanyFragment = VytahniPrvniKodovyBlok(odpoved.ToString());
        string vyslednyObsah = stavajiciObsah != null && !string.IsNullOrWhiteSpace(puvodniMetoda) && !string.IsNullOrWhiteSpace(cilovaMetoda)
            ? NahradBlokMetodyVSouboru(stavajiciObsah, cilovaMetoda, vygenerovanyFragment, krok.Popis, prubehCallback)
            : OverBezpecnostCelehoSouboru(stavajiciObsah, vygenerovanyFragment, krok.Popis, prubehCallback);

        krok.NavrzenyObsah = vyslednyObsah;
        return vyslednyObsah;
    }

    public static async Task<string> ZkontrolujKrokAsync(
        HttpClient client,
        string model,
        WorkspaceInfo workspace,
        FactoryPlans plan,
        FactorySteps krok,
        Action<string>? prubehCallback = null)
    {
        if (string.IsNullOrWhiteSpace(krok.NavrzenyObsah))
        {
            throw new InvalidOperationException("Krok nemá žádný navržený obsah ke kontrole.");
        }

        string? puvodniSoubor = null;
        try
        {
            puvodniSoubor = WorkspaceService.NactiSoubor(workspace, krok.CilovySoubor);
        }
        catch (FileNotFoundException)
        {
            puvodniSoubor = null;
        }

        string automatickaDiagnostika = SestavAutomatickouDiagnostiku(puvodniSoubor, krok.NavrzenyObsah, krok.Popis);
        string? cilovaMetoda = ExtrahujNazevCiloveMetody(krok.Popis);
        string? puvodniCilovyBlok = !string.IsNullOrWhiteSpace(puvodniSoubor) && !string.IsNullOrWhiteSpace(cilovaMetoda)
            ? ExtrahujBlokMetody(puvodniSoubor, cilovaMetoda)
            : null;
        string? novyCilovyBlok = !string.IsNullOrWhiteSpace(cilovaMetoda)
            ? ExtrahujBlokMetody(krok.NavrzenyObsah, cilovaMetoda)
            : null;

        bool mameZuzenyRozsah = !string.IsNullOrWhiteSpace(puvodniCilovyBlok) && !string.IsNullOrWhiteSpace(novyCilovyBlok);

        StringBuilder promptBuilder = new();
        promptBuilder.AppendLine($"Proveď přísný RLHF audit navrženého obsahu souboru pro projekt \"{workspace.NazevProjektu}\".");
        promptBuilder.AppendLine("Povinný jazyk odpovědi: VÝHRADNĚ ČEŠTINA (tvrdý zákaz anglických nadpisů a vět typu 'Explanation of Changes', 'Method Refactoring', 'Error Handling').");
        promptBuilder.AppendLine($"Původní zadání: {plan.Zadani}");
        promptBuilder.AppendLine($"Cílový soubor: {krok.CilovySoubor}");
        promptBuilder.AppendLine($"Popis kroku: {krok.Popis}");

        if (!string.IsNullOrWhiteSpace(automatickaDiagnostika))
        {
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("AUTOMATICKÁ DETEKCE NESHOD (pokud obsahuje varování, MUSÍŠ je uvést a udělit PENALIZACI / verdikt K DOPRACOVÁNÍ):");
            promptBuilder.AppendLine(automatickaDiagnostika);
        }

        if (mameZuzenyRozsah)
        {
            List<string> puvodniMetodySouboru = ExtrahujDeklaraceMetod(puvodniSoubor!);
            List<string> noveMetodySouboru = ExtrahujDeklaraceMetod(krok.NavrzenyObsah);
            List<string> identifikatorySouboru = ExtrahujIdentifikatory(puvodniSoubor!);

            promptBuilder.AppendLine();
            promptBuilder.AppendLine($"Rozsah kontroly je zúžen na cílovou metodu {cilovaMetoda}() (ostatní metody v souboru jsou ponechány v kontextu):");
            if (puvodniMetodySouboru.Count > 0)
            {
                promptBuilder.AppendLine($"Metody v původním souboru: {string.Join(", ", puvodniMetodySouboru)}");
                promptBuilder.AppendLine($"Metody v navrženém souboru: {string.Join(", ", noveMetodySouboru)}");
            }
            if (identifikatorySouboru.Count > 0)
            {
                promptBuilder.AppendLine($"Existující identifikátory v původním souboru: {string.Join(", ", identifikatorySouboru.Take(45))}");
            }

            promptBuilder.AppendLine();
            promptBuilder.AppendLine($"Původní kód metody {cilovaMetoda}() před úpravou:");
            promptBuilder.AppendLine("```csharp");
            promptBuilder.AppendLine(puvodniCilovyBlok);
            promptBuilder.AppendLine("```");

            promptBuilder.AppendLine();
            promptBuilder.AppendLine($"Nový kód metody {cilovaMetoda}() po úpravě:");
            promptBuilder.AppendLine("```csharp");
            promptBuilder.AppendLine(novyCilovyBlok);
            promptBuilder.AppendLine("```");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(puvodniSoubor))
            {
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("Původní soubor před úpravou:");
                promptBuilder.AppendLine("```csharp");
                promptBuilder.AppendLine(puvodniSoubor);
                promptBuilder.AppendLine("```");
            }

            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Navržený obsah souboru po úpravě:");
            promptBuilder.AppendLine("```csharp");
            promptBuilder.AppendLine(krok.NavrzenyObsah);
            promptBuilder.AppendLine("```");
        }

        promptBuilder.AppendLine();
        promptBuilder.AppendLine("Krutě penalizuj (označ jako SELHÁNÍ / K DOPRACOVÁNÍ) POUZE tehdy, když v dodaném kódu skutečně nastane:");
        promptBuilder.AppendLine("- přepsání souboru na jiný název třídy nebo namespace oproti původnímu kódu,");
        promptBuilder.AppendLine("- zástupné komentáře typu '// ...' nebo vynechaná těla metod,");
        promptBuilder.AppendLine("- smazání existujících metod nebo volání metod, které v původním kódu byly,");
        promptBuilder.AppendLine("- přejmenování nebo vymyšlení proměnných, polí či metod oproti dodanému kódu,");
        promptBuilder.AppendLine("- chyby kompilace, nedefinované proměnné, chybějící nullability nebo rozbité okrajové případy,");
        promptBuilder.AppendLine("- gramatické chyby, překlepy, záměna pojmů nebo míchání vykání a tykání v českých výpisech.");
        promptBuilder.AppendLine();
        promptBuilder.AppendLine("PRAVIDLA PRO PSANÍ AUDITU (DŮLEŽITÉ):");
        promptBuilder.AppendLine("- Reaguj PŘESNĚ a POUZE na to, co je v zadaném rozsahu skutečně změněno nebo chybí.");
        promptBuilder.AppendLine("- V bodech 2 a 5 uváděj POUZE skutečné rozdíly a reálné nálezy zjištěné přímým porovnáním původního a nového kódu (včetně názvu konkrétní metody nebo řádku).");
        promptBuilder.AppendLine("- NIKDY neopisuj kontrolní odrážky ze zadání jako domnělé chyby, pokud v kódu skutečně nenastaly (např. netvrď, že je něco zkomentováno, přesunuto nebo přejmenováno, pokud to v kódu reálně není).");
        promptBuilder.AppendLine("- Pokud v kódu žádná ze zakázaných chyb nenastala, napiš v bodech 2 a 5 výslovně, že k žádnému z těchto porušení nedošlo.");
        promptBuilder.AppendLine();
        promptBuilder.AppendLine("Odpověz stručně a přehledně v ČEŠTINĚ v těchto bodech:");
        promptBuilder.AppendLine("1. Verdikt: SCHVÁLENO / K DOPRACOVÁNÍ");
        promptBuilder.AppendLine("2. Kontrola zachování metod, volání a názvů proměnných (pouze reálné nálezy)");
        promptBuilder.AppendLine("3. Splnění zadání a okrajové případy");
        promptBuilder.AppendLine("4. Gramatika a terminologie českých textů");
        promptBuilder.AppendLine("5. Konkrétní seznam nutných oprav (pouze skutečné chyby, pokud není schváleno)");

        List<OllamaMessage> zpravy =
        [
            new OllamaMessage { Role = "user", Content = promptBuilder.ToString() }
        ];

        StringBuilder revize = new();
        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            model,
            zpravy,
            chunk =>
            {
                revize.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: true,
            vlastniSystemovyPrompt: "Jsi přísný český revizor C# kódu. Odpovídáš VÝHRADNĚ spisovnou češtinou, reaguješ přesně jen na skutečné rozdíly v zadaném kódu a nikdy nevymýšlíš neexistující chyby."
        );

        string textRevize = revize.ToString();
        plan.PoznamkyZKontroly = textRevize;
        return textRevize;
    }

    public static async Task<string> SpustMultiModelovyCyklusAsync(
        HttpClient client,
        FactoryRoleModels roleModely,
        WorkspaceInfo workspace,
        WorkspaceService workspaceService,
        FactoryPlans plan,
        FactorySteps krok,
        Action<string>? prubehCallback = null)
    {
        if (!workspace.JePlatny)
        {
            throw new InvalidOperationException("Není načten platný pracovní prostor.");
        }

        StringBuilder protokol = new();

        void LogSekce(string titulek, string obsah)
        {
            string blok = $"\n\n=== {titulek} ===\n{obsah.Trim()}\n";
            protokol.Append(blok);
            prubehCallback?.Invoke(blok);
        }

        string? puvodniSoubor = null;
        try
        {
            puvodniSoubor = WorkspaceService.NactiSoubor(workspace, krok.CilovySoubor);
        }
        catch (FileNotFoundException)
        {
            puvodniSoubor = null;
        }

        // 1. ŠÉF (qwen2.5:7b) zadává jasný úkol pro krok
        StringBuilder zadaniSefa = new();
        string promptSefZadani = $$"""
            Jsi ŠÉF továrny ({{{roleModely.SefModel}}}). Zadej jasný, věcný a minimální úkol pro tento krok. Piš výhradně česky.
            Projekt: {{{workspace.NazevProjektu}}}
            Původní zadání: {{{plan.Zadani}}}
            Cílový soubor: {{{krok.CilovySoubor}}}
            Akce: {{{krok.Akce}}}
            Popis kroku: {{{krok.Popis}}}

            Urči přesně:
            1. Co je hlavním cílem úpravy (a čeho se nesmí dotknout – žádné přepisování třídy, žádné mazání volání metod ani přejmenovávání proměnných).
            2. Jaké přesné zadání předáváš jazykovému hlídači ({{{roleModely.JazykModel}}}) a hlavnímu kodérovi ({{{roleModely.KoderModel}}}).
            3. Jaká kritéria musí splnit finální výsledek při závěrečné kontrole.
            """;

        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            roleModely.SefModel,
            [new OllamaMessage { Role = "user", Content = promptSefZadani }],
            chunk =>
            {
                zadaniSefa.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: false,
            vlastniSystemovyPrompt: "Jsi šéf vývojového cyklu. Piš stručně, věcně a výhradně česky. Nerozšiřuj zadání nad rámec požadavku."
        );
        LogSekce($"1. ZADÁNÍ ŠÉFA ({roleModely.SefModel})", zadaniSefa.ToString());

        // 2. JAZYK (gemma2:9b) připraví jazykové a terminologické pokyny
        StringBuilder jazykPokyny = new();
        string promptJazyk = $$"""
            Jsi jazykový a terminologický specialista ({{{roleModely.JazykModel}}}). Piš výhradně česky.
            Zadání od šéfa:
            {{{zadaniSefa}}}

            Popis kroku: {{{krok.Popis}}}

            Připrav stručné pokyny pro české texty, výpisy, hlášky a komentáře:
            - gramatika, rody, shoda podmětu s přísudkem, bez překlepů,
            - jednotné oslovení (nekřížit vykání a tykání),
            - přesná terminologie v souladu s projektem.
            """;

        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            roleModely.JazykModel,
            [new OllamaMessage { Role = "user", Content = promptJazyk }],
            chunk =>
            {
                jazykPokyny.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: false,
            vlastniSystemovyPrompt: "Jsi specialista na spisovnou a věcně přesnou češtinu. Piš stručně, jasně a výhradně česky."
        );
        LogSekce($"2. JAZYKOVÉ POKYNY ({roleModely.JazykModel})", jazykPokyny.ToString());

        // 3. HLAVNÍ KODÉR (qwen2.5-coder:7b) provede úpravu kódu (s případnou zálohou mistral:latest při prázdném výsledku)
        string vyslednyKod = await VygenerujObsahSouboruAsync(
            client,
            roleModely.KoderModel,
            workspace,
            workspaceService,
            krok,
            prubehCallback,
            jazykovePokyny: jazykPokyny.ToString(),
            zadaniOdSefa: zadaniSefa.ToString()
        );

        if (string.IsNullOrWhiteSpace(vyslednyKod) && !string.IsNullOrWhiteSpace(roleModely.ZalohaModel))
        {
            LogSekce($"3a. ZÁLOHA / POMOC ({roleModely.ZalohaModel})", "Hlavní kodér vrátil prázdný výstup, zkouším záložní model.");
            vyslednyKod = await VygenerujObsahSouboruAsync(
                client,
                roleModely.ZalohaModel,
                workspace,
                workspaceService,
                krok,
                prubehCallback,
                jazykovePokyny: jazykPokyny.ToString(),
                zadaniOdSefa: zadaniSefa.ToString()
            );
        }
        LogSekce($"3. ÚPRAVA KÓDU ({roleModely.KoderModel})", "Kód vygenerován a uložen do navrženého obsahu kroku.");

        string automatickaDiagnostika = SestavAutomatickouDiagnostiku(puvodniSoubor, krok.NavrzenyObsah ?? string.Empty, krok.Popis);
        if (!string.IsNullOrWhiteSpace(automatickaDiagnostika))
        {
            LogSekce("3b. AUTOMATICKÁ KONTROLA STRUKTURY A VOLÁNÍ", automatickaDiagnostika);
        }

        string? cilovaMetoda = ExtrahujNazevCiloveMetody(krok.Popis);
        string? puvodniCilovyBlok = !string.IsNullOrWhiteSpace(puvodniSoubor) && !string.IsNullOrWhiteSpace(cilovaMetoda)
            ? ExtrahujBlokMetody(puvodniSoubor, cilovaMetoda)
            : null;
        string? novyCilovyBlok = !string.IsNullOrWhiteSpace(cilovaMetoda) && !string.IsNullOrWhiteSpace(krok.NavrzenyObsah)
            ? ExtrahujBlokMetody(krok.NavrzenyObsah, cilovaMetoda)
            : null;
        string kodProKontrolu = !string.IsNullOrWhiteSpace(puvodniCilovyBlok) && !string.IsNullOrWhiteSpace(novyCilovyBlok)
            ? $"// Původní metoda {cilovaMetoda}():\n{puvodniCilovyBlok}\n\n// Upravená metoda {cilovaMetoda}():\n{novyCilovyBlok}"
            : (krok.NavrzenyObsah ?? string.Empty);

        // 4. TESTER (qwen2.5-coder:7b) zkontroluje okrajové případy, indexy, nullability a dopady
        StringBuilder testReport = new();
        string promptTester = $$"""
            Jsi TESTER ({{{roleModely.TesterModel}}}). Piš výhradně česky. Prověř navržený kód z pohledu chyb, zachování volání, názvů proměnných a okrajových případů.
            Zadání šéfa:
            {{{zadaniSefa}}}

            Popis kroku: {{{krok.Popis}}}

            Automatická diagnostika:
            {{{(string.IsNullOrWhiteSpace(automatickaDiagnostika) ? "Bez automaticky zachycených strukturálních chyb." : automatickaDiagnostika)}}}

            Kód ke kontrole:
            ```csharp
            {{{kodProKontrolu}}}
            ```

            Reaguj přesně jen na to, co je v zadaném kódu skutečně přítomno nebo změněno:
            - zda nezmizela žádná existující metoda nebo volání metody z původního kódu,
            - zda nedošlo k přejmenování třídy, proměnných nebo vložení zástupných komentářů '// ...',
            - prázdné/neplatné vstupy a mezní indexy kolekcí (např. prázdný seznam / .Last()),
            - stručný seznam případných rizik nebo oprav v češtině (pouze reálně zjištěné nálezy, neopisuj kontrolní body jako smyšlené chyby).
            """;

        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            roleModely.TesterModel,
            [new OllamaMessage { Role = "user", Content = promptTester }],
            chunk =>
            {
                testReport.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: true,
            vlastniSystemovyPrompt: "Jsi přísný tester kódu. Reaguj přesně jen na reálné rozdíly v zadaném kódu, stručně a výhradně v češtině."
        );
        LogSekce($"4. TESTER ({roleModely.TesterModel})", testReport.ToString());

        // 5. ZÁVĚREČNÁ KONTROLA A HODNOCENÍ FINÁLNÍHO VÝSLEDKU: ŠÉF + KODÉR
        StringBuilder koderPosudek = new();
        string promptKoderAudit = $$"""
            Jsi HLAVNÍ KODÉR ({{{roleModely.KoderModel}}}) a pomáháš šéfovi s technickým ověřením finálního výsledku. Piš výhradně česky.
            Původní zadání: {{{plan.Zadani}}}
            Zadání šéfa:
            {{{zadaniSefa}}}

            Automatická diagnostika:
            {{{(string.IsNullOrWhiteSpace(automatickaDiagnostika) ? "Bez automaticky zachycených strukturálních chyb." : automatickaDiagnostika)}}}

            Report testera:
            {{{testReport}}}

            Kód k technickému ověření:
            ```csharp
            {{{kodProKontrolu}}}
            ```

            Zhodnoť technicky a stručně v češtině (pouze reálně ověřené nálezy, reaguj jen na to, co je v kódu, bez opisování odrážek jako smyšlených chyb):
            - zda je kód syntakticky a logicky v pořádku,
            - zda se zachovala existující logika, volání metod a názvy proměnných bez zástupných komentářů '// ...',
            - jaké konkrétní body předáváš šéfovi k finálnímu rozhodnutí.
            """;

        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            roleModely.KoderModel,
            [new OllamaMessage { Role = "user", Content = promptKoderAudit }],
            chunk =>
            {
                koderPosudek.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: true,
            vlastniSystemovyPrompt: "Jsi technický revizor kódu. Hodnoť přesně, věcně a výhradně česky podle skutečného obsahu kódu."
        );
        LogSekce($"5a. TECHNICKÉ OVĚŘENÍ KODÉRA ({roleModely.KoderModel})", koderPosudek.ToString());

        StringBuilder finalniHodnoceniSefa = new();
        string promptSefFinale = $$"""
            Jsi ŠÉF ({{{roleModely.SefModel}}}) a společně s hlavním kodérem ({{{roleModely.KoderModel}}}) kontroluješ a hodnotíš FINÁLNÍ VÝSLEDEK. Piš výhradně česky.
            Původní zadání: {{{plan.Zadani}}}
            Cílový soubor: {{{krok.CilovySoubor}}}
            Popis kroku: {{{krok.Popis}}}

            Automatická diagnostika:
            {{{(string.IsNullOrWhiteSpace(automatickaDiagnostika) ? "Bez automaticky zachycených strukturálních chyb." : automatickaDiagnostika)}}}

            Jazykový rámec (gemma2:9b):
            {{{jazykPokyny}}}

            Report testera:
            {{{testReport}}}

            Technický posudek hlavního kodéra:
            {{{koderPosudek}}}

            Vydej stručné a jasné finální hodnocení v češtině (pokud automatická diagnostika nebo tester hlásí reálně smazané volání metody, zástupné '// ...' nebo změnu třídy, MUSÍŠ dát verdikt K DOPRACOVÁNÍ; reaguj přesně jen na reálné nálezy a neuváděj smyšlené chyby):
            - Verdikt: SCHVÁLENO / K DOPRACOVÁNÍ
            - Splnění zadání, zachování metod/proměnných a kvalita češtiny
            - Případné zbývající poznámky nebo další krok.
            """;

        await OllamaClient.PosliDotazStreamovaneAsync(
            client,
            roleModely.SefModel,
            [new OllamaMessage { Role = "user", Content = promptSefFinale }],
            chunk =>
            {
                finalniHodnoceniSefa.Append(chunk);
                prubehCallback?.Invoke(chunk);
            },
            mameRagKontext: true,
            vlastniSystemovyPrompt: "Jsi šéf továrny. Vydávej jasný, spravedlivý a stručný finální verdikt výhradně v češtině."
        );
        LogSekce($"5b. FINÁLNÍ HODNOCENÍ ŠÉFA + KODÉRA ({roleModely.SefModel} + {roleModely.KoderModel})", finalniHodnoceniSefa.ToString());

        string celaRevize = protokol.ToString().Trim();
        plan.PoznamkyZKontroly = celaRevize;
        return celaRevize;
    }

    private static string? ExtrahujNazevCiloveMetody(string? popis)
    {
        if (string.IsNullOrWhiteSpace(popis))
        {
            return null;
        }

        Match shoda = Regex.Match(popis, @"\b([A-Za-z_][A-Za-z0-9_]*)\s*\(\s*\)");
        return shoda.Success ? shoda.Groups[1].Value : null;
    }

    private static List<string> ExtrahujVolaniMetod(string kod, string vynechatMetodu)
    {
        HashSet<string> nalezene = new(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(kod, @"(?<!\.)\b([A-Za-z_][A-Za-z0-9_]*)\s*\("))
        {
            string nazev = m.Groups[1].Value;
            if (!KlicovaSlovaCSharp.Contains(nazev) && !string.Equals(nazev, vynechatMetodu, StringComparison.Ordinal))
            {
                nalezene.Add(nazev);
            }
        }

        return [.. nalezene];
    }

    private static List<string> ExtrahujDeklaraceMetod(string kod)
    {
        HashSet<string> nalezene = new(StringComparer.Ordinal);
        string vzor = @"\b(?:public|private|internal|protected|static|async|virtual|override|sealed|partial|new|\s)+[A-Za-z0-9_<>,\[\]\?\.]+\s+([A-Za-z_][A-Za-z0-9_]*)\s*\(";
        foreach (Match m in Regex.Matches(kod, vzor))
        {
            string nazev = m.Groups[1].Value;
            if (!KlicovaSlovaCSharp.Contains(nazev))
            {
                nalezene.Add(nazev);
            }
        }

        return [.. nalezene];
    }

    private static List<string> ExtrahujIdentifikatory(string kod)
    {
        HashSet<string> nalezene = new(StringComparer.Ordinal);
        string bezRetezcu = Regex.Replace(kod, "\"(?:\\\\.|[^\"\\\\])*\"", "\"\"");
        foreach (Match m in Regex.Matches(bezRetezcu, @"\b([a-z_][A-Za-z0-9_]*)\b"))
        {
            string nazev = m.Groups[1].Value;
            if (nazev.Length >= 3 && !KlicovaSlovaCSharp.Contains(nazev))
            {
                nalezene.Add(nazev);
            }
        }

        return [.. nalezene];
    }

    private static string SestavAutomatickouDiagnostiku(string? puvodniSoubor, string navrzenyObsah, string popisKroku)
    {
        List<string> varovani = [];

        if (Regex.IsMatch(navrzenyObsah, @"//\s*\.\.\."))
        {
            varovani.Add("- KRITICKÁ CHYBA: Navržený kód obsahuje zástupný komentář '// ...' místo skutečné implementace.");
        }

        if (string.IsNullOrWhiteSpace(puvodniSoubor))
        {
            return string.Join("\n", varovani);
        }

        Match puvodniTrida = Regex.Match(puvodniSoubor, @"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)");
        Match novaTrida = Regex.Match(navrzenyObsah, @"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)");
        if (puvodniTrida.Success && novaTrida.Success && puvodniTrida.Groups[1].Value != novaTrida.Groups[1].Value)
        {
            varovani.Add($"- KRITICKÁ CHYBA: Změněn název třídy z '{puvodniTrida.Groups[1].Value}' na '{novaTrida.Groups[1].Value}'.");
        }

        List<string> puvodniMetody = ExtrahujDeklaraceMetod(puvodniSoubor);
        List<string> noveMetody = ExtrahujDeklaraceMetod(navrzenyObsah);
        foreach (string metoda in puvodniMetody)
        {
            if (!noveMetody.Contains(metoda) && !popisKroku.Contains($"odstranit {metoda}", StringComparison.OrdinalIgnoreCase) && !popisKroku.Contains($"smazat {metoda}", StringComparison.OrdinalIgnoreCase))
            {
                varovani.Add($"- KRITICKÁ CHYBA: Ze souboru zmizela existující metoda '{metoda}()'.");
            }
        }

        string? cilovaMetoda = ExtrahujNazevCiloveMetody(popisKroku);
        if (!string.IsNullOrWhiteSpace(cilovaMetoda))
        {
            string? puvodniBlok = ExtrahujBlokMetody(puvodniSoubor, cilovaMetoda);
            string? novyBlok = ExtrahujBlokMetody(navrzenyObsah, cilovaMetoda);
            if (!string.IsNullOrWhiteSpace(puvodniBlok) && !string.IsNullOrWhiteSpace(novyBlok))
            {
                foreach (string volani in ExtrahujVolaniMetod(puvodniBlok, cilovaMetoda))
                {
                    if (!Regex.IsMatch(novyBlok, $@"\b{Regex.Escape(volani)}\s*\(") &&
                        !popisKroku.Contains($"odstranit {volani}", StringComparison.OrdinalIgnoreCase) &&
                        !popisKroku.Contains($"smazat {volani}", StringComparison.OrdinalIgnoreCase))
                    {
                        varovani.Add($"- VAROVÁNÍ / CHYBA: V upravené metodě '{cilovaMetoda}()' zmizelo existující volání '{volani}()'.");
                    }
                }
            }
        }

        return string.Join("\n", varovani);
    }

    private static string OverBezpecnostCelehoSouboru(
        string? puvodniSoubor,
        string vygenerovanyFragment,
        string popisKroku,
        Action<string>? prubehCallback)
    {
        if (string.IsNullOrWhiteSpace(puvodniSoubor))
        {
            return vygenerovanyFragment;
        }

        if (Regex.IsMatch(vygenerovanyFragment, @"//\s*\.\.\."))
        {
            prubehCallback?.Invoke("\n[POJISTKA TOVÁRNY]: Model vrátil zástupný komentář '// ...'. Původní soubor nebyl přepsán.\n");
            return puvodniSoubor;
        }

        Match puvodniTrida = Regex.Match(puvodniSoubor, @"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)");
        Match novaTrida = Regex.Match(vygenerovanyFragment, @"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)");
        if (puvodniTrida.Success && novaTrida.Success && puvodniTrida.Groups[1].Value != novaTrida.Groups[1].Value)
        {
            prubehCallback?.Invoke($"\n[POJISTKA TOVÁRNY]: Model změnil třídu z '{puvodniTrida.Groups[1].Value}' na '{novaTrida.Groups[1].Value}'. Původní soubor byl zachován.\n");
            return puvodniSoubor;
        }

        List<string> puvodniMetody = ExtrahujDeklaraceMetod(puvodniSoubor);
        List<string> noveMetody = ExtrahujDeklaraceMetod(vygenerovanyFragment);
        foreach (string metoda in puvodniMetody)
        {
            if (!noveMetody.Contains(metoda) &&
                !popisKroku.Contains($"odstranit {metoda}", StringComparison.OrdinalIgnoreCase) &&
                !popisKroku.Contains($"smazat {metoda}", StringComparison.OrdinalIgnoreCase))
            {
                prubehCallback?.Invoke($"\n[POJISTKA TOVÁRNY]: Ve výstupu chybí existující metoda '{metoda}()'. Původní soubor byl zachován.\n");
                return puvodniSoubor;
            }
        }

        return vygenerovanyFragment;
    }

    private static (int StartIndex, int EndIndex)? NajdiRozsahBlokuMetody(string kod, string nazevMetody)
    {
        string vzor = $@"\b(?:public|private|internal|protected|static|async|virtual|override|sealed|partial|new|\s)+[A-Za-z0-9_<>,\[\]\?\.\s]+\s+{Regex.Escape(nazevMetody)}\s*\([^\)]*\)";
        Match podpis = Regex.Match(kod, vzor, RegexOptions.Multiline);
        if (!podpis.Success)
        {
            return null;
        }

        int zacatekOtevreneZavorky = kod.IndexOf('{', podpis.Index + podpis.Length);
        if (zacatekOtevreneZavorky < 0)
        {
            return null;
        }

        int urovenZavorek = 0;
        bool vRetezci = false;
        bool vZnakovemLiteralu = false;
        bool vRadkovemKomentari = false;
        bool vBlokovemKomentari = false;

        for (int i = zacatekOtevreneZavorky; i < kod.Length; i++)
        {
            char aktualni = kod[i];
            char dalsi = i + 1 < kod.Length ? kod[i + 1] : '\0';

            if (vRadkovemKomentari)
            {
                if (aktualni == '\n') vRadkovemKomentari = false;
                continue;
            }

            if (vBlokovemKomentari)
            {
                if (aktualni == '*' && dalsi == '/')
                {
                    vBlokovemKomentari = false;
                    i++;
                }
                continue;
            }

            if (vRetezci)
            {
                if (aktualni == '\\') { i++; continue; }
                if (aktualni == '"') vRetezci = false;
                continue;
            }

            if (vZnakovemLiteralu)
            {
                if (aktualni == '\\') { i++; continue; }
                if (aktualni == '\'') vZnakovemLiteralu = false;
                continue;
            }

            if (aktualni == '/' && dalsi == '/') { vRadkovemKomentari = true; i++; continue; }
            if (aktualni == '/' && dalsi == '*') { vBlokovemKomentari = true; i++; continue; }
            if (aktualni == '"') { vRetezci = true; continue; }
            if (aktualni == '\'') { vZnakovemLiteralu = true; continue; }

            if (aktualni == '{')
            {
                urovenZavorek++;
            }
            else if (aktualni == '}')
            {
                urovenZavorek--;
                if (urovenZavorek == 0)
                {
                    int radekStart = kod.LastIndexOf('\n', podpis.Index);
                    int startIndex = radekStart >= 0 ? radekStart + 1 : podpis.Index;
                    int endIndex = i + 1;
                    return (startIndex, endIndex);
                }
            }
        }

        return null;
    }

    private static string? ExtrahujBlokMetody(string kod, string nazevMetody)
    {
        (int StartIndex, int EndIndex)? rozsah = NajdiRozsahBlokuMetody(kod, nazevMetody);
        if (rozsah == null)
        {
            return null;
        }

        return kod[rozsah.Value.StartIndex..rozsah.Value.EndIndex].TrimEnd();
    }

    private static string NahradBlokMetodyVSouboru(
        string puvodniSoubor,
        string nazevMetody,
        string novyFragment,
        string popisKroku,
        Action<string>? prubehCallback)
    {
        string vycistenyFragment = novyFragment.Trim();
        string? extrahovanaNovaMetoda = ExtrahujBlokMetody(vycistenyFragment, nazevMetody);
        string finalniMetoda = !string.IsNullOrWhiteSpace(extrahovanaNovaMetoda)
            ? extrahovanaNovaMetoda
            : vycistenyFragment;

        (int StartIndex, int EndIndex)? rozsah = NajdiRozsahBlokuMetody(puvodniSoubor, nazevMetody);
        if (rozsah == null)
        {
            return puvodniSoubor;
        }

        string puvodniBlok = puvodniSoubor[rozsah.Value.StartIndex..rozsah.Value.EndIndex];

        if (Regex.IsMatch(finalniMetoda, @"//\s*\.\.\."))
        {
            prubehCallback?.Invoke($"\n[POJISTKA TOVÁRNY]: V metodě {nazevMetody}() byl detekován zástupný komentář '// ...'. Původní metoda byla zachována.\n");
            return puvodniSoubor;
        }

        foreach (string volani in ExtrahujVolaniMetod(puvodniBlok, nazevMetody))
        {
            if (!Regex.IsMatch(finalniMetoda, $@"\b{Regex.Escape(volani)}\s*\(") &&
                !popisKroku.Contains($"odstranit {volani}", StringComparison.OrdinalIgnoreCase) &&
                !popisKroku.Contains($"smazat {volani}", StringComparison.OrdinalIgnoreCase))
            {
                prubehCallback?.Invoke($"\n[POJISTKA TOVÁRNY]: V metodě {nazevMetody}() zmizelo existující volání '{volani}()'. Původní metoda byla zachována bez rozbití.\n");
                return puvodniSoubor;
            }
        }

        return string.Concat(
            puvodniSoubor[..rozsah.Value.StartIndex],
            finalniMetoda,
            puvodniSoubor[rozsah.Value.EndIndex..]);
    }

    private static FactoryPlans ZpracujPlanZTextu(string surovyText, string puvodniZadani, WorkspaceInfo? workspace = null)
    {
        List<string> kandidatiJson = VytahniKandidatyJson(surovyText);
        foreach (string kandidat in kandidatiJson)
        {
            if (string.IsNullOrWhiteSpace(kandidat))
            {
                continue;
            }

            string[] pokusy = [kandidat, OpravNeplatneEscapeSekvenceVJsonu(kandidat)];
            foreach (string pokus in pokusy)
            {
                try
                {
                    FactoryPlans? nactenyPlan = JsonSerializer.Deserialize<FactoryPlans>(pokus, JsonVystupniNastaveni);
                    if (nactenyPlan != null && (!string.IsNullOrWhiteSpace(nactenyPlan.ShrnutiAnalyzy) || (nactenyPlan.Kroky != null && nactenyPlan.Kroky.Count > 0)))
                    {
                        nactenyPlan.Zadani = puvodniZadani;
                        nactenyPlan.Kroky ??= [];

                        for (int i = 0; i < nactenyPlan.Kroky.Count; i++)
                        {
                            FactorySteps krok = nactenyPlan.Kroky[i];
                            if (krok.Poradi <= 0)
                            {
                                krok.Poradi = i + 1;
                            }

                            if (!string.IsNullOrWhiteSpace(krok.CilovySoubor) && workspace != null && workspace.RelativniCestySouboru.Count > 0)
                            {
                                krok.CilovySoubor = NormalizujRelativniCestu(krok.CilovySoubor, workspace);
                            }
                        }

                        if (string.IsNullOrWhiteSpace(nactenyPlan.ShrnutiAnalyzy))
                        {
                            nactenyPlan.ShrnutiAnalyzy = $"Připraven plán s {nactenyPlan.Kroky.Count} kroky.";
                        }

                        return nactenyPlan;
                    }
                }
                catch (JsonException)
                {
                    // Zkus další variantu nebo kandidáta JSONu
                }
            }
        }

        string cistyText = Regex.Replace(surovyText ?? string.Empty, @"```[a-zA-Z0-9_-]*\s*|```", string.Empty).Trim();
        return new FactoryPlans
        {
            Zadani = puvodniZadani,
            ShrnutiAnalyzy = string.IsNullOrWhiteSpace(cistyText) ? "Analýza nevrátila žádný text." : cistyText,
            Kroky = []
        };
    }

    private static string OpravNeplatneEscapeSekvenceVJsonu(string json)
    {
        return Regex.Replace(json, @"\\(?![""\\/bfnrtu])", @"\\");
    }

    private static string NormalizujRelativniCestu(string zadanaCesta, WorkspaceInfo workspace)
    {
        string normalizovana = zadanaCesta.Replace('/', '\\').Trim();

        if (!string.IsNullOrWhiteSpace(workspace.KorenovaCesta))
        {
            string koren = workspace.KorenovaCesta.Replace('/', '\\').TrimEnd('\\') + "\\";
            if (normalizovana.StartsWith(koren, StringComparison.OrdinalIgnoreCase))
            {
                normalizovana = normalizovana[koren.Length..];
            }
        }

        string? presnaShoda = workspace.RelativniCestySouboru.FirstOrDefault(
            r => string.Equals(r.Replace('/', '\\'), normalizovana, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(presnaShoda))
        {
            return presnaShoda;
        }

        string? koncovkaShoda = workspace.RelativniCestySouboru.FirstOrDefault(
            r => r.Replace('/', '\\').EndsWith("\\" + normalizovana, StringComparison.OrdinalIgnoreCase) ||
                 normalizovana.EndsWith("\\" + r.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(koncovkaShoda))
        {
            return koncovkaShoda;
        }

        string nazevSouboru = Path.GetFileName(normalizovana);
        if (!string.IsNullOrWhiteSpace(nazevSouboru))
        {
            List<string> shodyPodleNazvu = [.. workspace.RelativniCestySouboru.Where(r => string.Equals(Path.GetFileName(r), nazevSouboru, StringComparison.OrdinalIgnoreCase))];
            if (shodyPodleNazvu.Count == 1)
            {
                return shodyPodleNazvu[0];
            }
        }

        return normalizovana;
    }

    private static List<string> VytahniKandidatyJson(string text)
    {
        List<string> kandidati = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return kandidati;
        }

        foreach (Match blok in Regex.Matches(text, @"```(?:json)?\s*(\{[\s\S]*?\})\s*```", RegexOptions.IgnoreCase))
        {
            kandidati.Add(blok.Groups[1].Value.Trim());
        }

        int prvniSlozena = text.IndexOf('{');
        int posledniSlozena = text.LastIndexOf('}');
        if (prvniSlozena >= 0 && posledniSlozena > prvniSlozena)
        {
            kandidati.Add(text[prvniSlozena..(posledniSlozena + 1)].Trim());
        }

        return kandidati;
    }

    private static string VytahniPrvniKodovyBlok(string text)
    {
        List<ChatBlok> bloky = MarkdownParser.RozdelNaBloky(text);
        KodBlok? prvniKod = bloky.OfType<KodBlok>().FirstOrDefault();
        return prvniKod != null ? prvniKod.Obsah : text.Trim();
    }
}