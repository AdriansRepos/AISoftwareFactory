## 🌐 Jazyk / Language Selection

*Klikněte na sekci níže pro zobrazení v češtině nebo angličtině.*
*Click on a section below to toggle between Czech and English.*

---

<details open>
<summary>🇨🇿 <strong>ČEŠTINA (Czech Version)</strong></summary>

# 🏭 AISoftwareFactory

Bezpečné, rychlé a 100% lokální desktopové prostředí pro řízenou práci s kódem nad lokálními LLM modely běžícími přes Ollama API. Postavené výhradně nad aktuálně načteným pracovním prostorem projektu bez znalostní báze (RAG) a bez rizika halucinací z cizích dat.

---

## 📋 O projektu

AISoftwareFactory je moderní desktopová WPF aplikace napsaná v C# / .NET 8, která poskytuje řízený tovární cyklus pro analýzu projektu, tvorbu plánu, cílené generování/úpravu kódu a kontrolu kroků nad lokálními modely skrze rozhraní Ollama. Aplikace klade důraz na maximální soukromí dat, nulovou závislost na cloudu a čistý kontext načteného projektu.

---

## ✨ Hlavní funkce

* 🔒 **100% Soukromí & Offline provoz:** Veškerý kód i dotazy se zpracovávají lokálně ve vaší RAM a VRAM grafické karty.

* 📂 **Práce výhradně nad načteným projektem:** Továrna pracuje čistě s aktuálně načteným pracovním prostorem (`WorkspaceService`), seznamem souborů projektu a případnými pravidly v `.editorconfig` – bez externí RAG databáze a cizích úryvků.

* 🧭 **Tovární cyklus (Plán → Generování → Kontrola → Uložení):** Přehledný pracovní postup rozdělený na analýzu a vytvoření plánu po souborech, generování/úpravu kódu, kontrolu kroku a bezpečné uložení se zálohou.

* 🎯 **Cílené úpravy metod a pojistky proti halucinacím:** Orchestrátor (`FactoryOrchestrator`) se zaměřuje na konkrétní metody/bloky a hlídá zachování existujících metod, volání i názvů identifikátorů, aby menší lokální modely zbytečně nerozbíjely existující logiku.

* 🖼️ **Podpora obrázků a Vision modelů:** Přímé připojení obrázků (`.png`, `.jpg`, `.jpeg`, `.bmp`) pro vizuální náhledy nebo výstupy aplikace s automatickým přepnutím na vizuální model (`llava:latest`).

* 💬 **Streaming odpovídání a chat pro připomínky:** Plynulé zobrazování výstupů v reálném čase bez zamrzání rozhraní a možnost psát doplňující dotazy či připomínky ke kódu.

* 🎨 **Přepínání vzhledu a kopírování kódu:** Podpora tmavého a světlého režimu (`TmavyMod.xaml` / `SvetlyMod.xaml`) a rychlé kopírování vygenerovaných kódových bloků jedním kliknutím.

---

## 🚀 Novinky ve verzi v1.0.0

* 🏭 **První vydání továrny (`v1.0.0`):** Kompletní tovární cyklus pro načtení pracovního prostoru, tvorbu plánu po souborech, generování a kontrolu kroků a ukládání změn se zálohou.

* 🧹 **Úplné odstranění RAG a znalostní báze:** Odstraněny služby i UI prvky pro lokální znalostní bázi a indexování chunků, aby továrna pracovala čistě nad aktuálním projektem bez cizích znalostí.

* ✂️ **Odlehčení práce se soubory:** Zjednodušen `DocumentReader` na rozpoznávání obrázků (`.png`, `.jpg`, `.jpeg`, `.bmp`) a načítání textových souborů v UTF-8 bez závislostí na PDF a DOCX knihovnách.

* 🛡️ **Ochrana existujícího kódu při úpravách:** Zpřesněna práce s bloky metod a automatická diagnostika v `FactoryOrchestrator` pro bezpečnější úpravy bez přepisování celé třídy nebo mazání volání.

---

## 🛠️ Použité technologie

* **Framework:** .NET 8.0 / C# 12
* **GUI:** WPF (Windows Presentation Foundation)
* **AI Provider:** Ollama REST API (`http://localhost:11434`)
* **Architektura:** Servisní architektura s oddělenými modely a službami (`Models` / `Services`)

### Knihovny:
- **System.Text.Json** – Serializace a zpracování strukturovaných dat a plánů.

---

## 🤖 Podporované modely

| Model | Velikost | Hlavní využití |
| :--- | :--- | :--- |
| **qwen2.5:7b** | ~4.7 GB | Analýza zadání, tvorba plánu a kontrola kroků |
| **qwen2.5-coder:7b** | ~4.7 GB | Generování a cílené úpravy C# kódu |
| **gemma2:9b** | ~5.4 GB | Jazykové a terminologické pokyny v češtině |
| **mistral:latest** | ~4.1 GB | Záložní model pro doplnění při prázdném výstupu |
| **llava:latest** | ~4.7 GB | Analýza obrázků, náhledů a vizuálních výstupů |

---

## ⚙️ Požadavky a Instalace

### 1. Prerekvizity
* **.NET 8.0 Desktop Runtime** (nebo novější)
* **Ollama** spuštěná na pozadí (`http://localhost:11434`)
* **OS:** Windows 10 / 11

### 2. Příprava modelů v Ollama
Otevřete příkazovou řádku (CMD / PowerShell) a stáhněte potřebné modely:

```bash
# 1. Plánování a kontrola
ollama pull qwen2.5:7b

# 2. Generování a úpravy kódu
ollama pull qwen2.5-coder:7b

# 3. Volitelně: Vision model pro obrázky
ollama pull llava:latest
```

## ⚙️ Požadavky a Instalace

OS: Windows 10 / 11
Runtime: .NET 8.0 Desktop Runtime (nebo novější)

- Stáhněte si odpovídající release / instalátor pro verzi v1.0.0.
- Projděte průvodcem instalace.
- Ujistěte se, že máte spuštěnou Ollamu a stažené požadované modely.

## Pro vývojáře (Ze zdrojových kódů):

Klonujte tento repozitář:
- git clone https://github.com/AdriansRepos/AISoftwareFactory.git

- Otevřete solution / projekt ve Visual Studio 2022 (verze 17.8 nebo novější).
- Zkontrolujte, že je cílový framework nastaven na .NET 8.0.
- Spusťte projekt stisknutím F5.

---

## 📸 Ukázky aplikace

#### Hlavní okno továrny

![Hlavní okno továrny](AISoftwareFactory/Assets/hlavni_okno.png)

#### Plán a kroky

![Plán a kroky](AISoftwareFactory/Assets/plan_kroky.png)

#### Výstup v okně

![Výstup v okně](AISoftwareFactory/Assets/vystup.png)

</details>

---

<details>
<summary>🇺🇸 <strong>ENGLISH (English Version)</strong></summary>

# 🏭 AISoftwareFactory

A secure, fast, and 100% local desktop workspace for controlled code work powered by local LLM models running via the Ollama API. Built strictly around the currently loaded project workspace without a knowledge base (RAG) or hallucinations from external data.

---

## 📋 About the Project

AISoftwareFactory is a modern WPF desktop application written in C# / .NET 8 that provides a structured factory workflow for project analysis, plan creation, targeted code generation/editing, and step verification using local models through Ollama. The application emphasizes data privacy, zero cloud dependencies, and a clean workspace context.

---

## ✨ Key Features

* 🔒 100% Privacy & Offline Operation: All code and prompts are processed locally within your system RAM and GPU VRAM.

* 📂 Strictly Scoped to the Loaded Project: Works cleanly with the currently loaded workspace (WorkspaceService), project file list, and optional .editorconfig rules—without an external RAG database or unrelated snippets.

* 🧭 Factory Cycle (Plan → Generate → Review → Save): Clear workflow split into file-by-file planning, code generation/editing, step review, and safe saving with backup.

* 🎯 Targeted Method Edits & Anti-Hallucination Guards: The orchestrator (FactoryOrchestrator) focuses on specific methods/blocks and checks preservation of existing methods, calls, and identifiers so smaller local models do not break working logic.

* 🖼️ Image & Vision Model Support: Direct attachment of images (.png, .jpg, .jpeg, .bmp) for visual previews or app outputs with automatic switching to a vision model (llava:latest).

* 💬 Streaming Output & Notes Chat: Smooth real-time streaming without freezing the UI, plus a chat box for follow-up questions and code notes.

* 🎨 Theme Switching & Code Copying: Supports dark and light themes (TmavyMod.xaml / SvetlyMod.xaml) along with one-click copying of generated code blocks.

---

## 🚀 What's New in v1.0.0

* 🏭 Initial Release (v1.0.0): Complete factory workflow for loading a workspace, creating a file-level plan, generating and reviewing steps, and saving changes with backup.

* 🧹 Full Removal of RAG & Knowledge Base: Removed RAG services and UI controls for local knowledge base indexing so the factory operates strictly over the active project.

* ✂️ Lightweight File Handling: Streamlined DocumentReader to image detection (.png, .jpg, .jpeg, .bmp) and UTF-8 text reading without PDF and DOCX library dependencies.

* 🛡️ Existing Code Protection: Improved method-block handling and automated diagnostics in FactoryOrchestrator to avoid unintended class rewrites or dropped method calls.

---

## 🛠️ Technologies Used

* Framework: .NET 8.0 / C# 12
* GUI: WPF (Windows Presentation Foundation)
* AI Provider: Ollama REST API (http://localhost:11434)
* Architecture: Clean service architecture with separated models and services (Models / Services)

### Libraries:
- System.Text.Json – Serialization and parsing of structured data and plans.

---

## 🤖 Supported Models

| Model | Size | Main Use Case |
| :--- | :--- | :--- |
| **qwen2.5:7b** | ~4.7 GB | Task analysis, plan creation, and step review |
| **qwen2.5-coder:7b** | ~4.7 GB | C# code generation and targeted edits |
| **gemma2:9b** | ~5.4 GB | Czech language and terminology guidance |
| **mistral:latest** | ~4.1 GB | Fallback model when output is empty |
| **llava:latest** | ~4.7 GB | mage, preview, and visual output analysis |

---

## ⚙️ Requirements & Installation

1. Prerequisites
- .NET 8.0 Desktop Runtime (or newer)
- Ollama running in the background (http://localhost:11434)
- OS: Windows 10 / 11

2. Preparing Models in Ollama
Open your command prompt (CMD / PowerShell) and pull the required models:

```bash
# 1. Planning and review
ollama pull qwen2.5:7b

# 2. Code generation and edits
ollama pull qwen2.5-coder:7b

# 3. Optional: Vision model for images
ollama pull llava:latest
```

### For developers (From Source):

Clone this repository:
- git clone https://github.com/AdriansRepos/AISoftwareFactory.git

- Open the solution / project in Visual Studio 2022 (version 17.8 or newer).
- Verify that the target framework is set to .NET 8.0.
- Run the project by pressing F5.

#### Release v1.0.0 is prepared in the repository along with its installer package.

- Download the corresponding release / installer for v1.0.0.
- Follow the setup wizard.
- Make sure Ollama and the required models are installed.

### Requirements:

- OS: Windows 10 / 11
- Runtime: .NET 8.0 Desktop Runtime (or newer)

## 📸 App Screenshots

#### Main Factory Window

![Main Factory Window](AISoftwareFactory/Assets/hlavni_okno.png)

#### Plan and Steps

![Plan and Steps](AISoftwareFactory/Assets/plan_kroky.png)

#### Output Window

![Output Window](AISoftwareFactory/Assets/vystup.png)

</details>