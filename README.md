# Jeek.Avalonia.Localization

[![NuGet Version](https://img.shields.io/nuget/v/Jeek.Avalonia.Localization?style=flat-square)](https://www.nuget.org/packages/Jeek.Avalonia.Localization)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Jeek.Avalonia.Localization?style=flat-square)](https://www.nuget.org/packages/Jeek.Avalonia.Localization)
[![Publish to NuGet](https://github.com/tifish/Jeek.Avalonia.Localization/actions/workflows/publish.yml/badge.svg)](https://github.com/tifish/Jeek.Avalonia.Localization/actions/workflows/publish.yml)
[![License](https://img.shields.io/github/license/tifish/Jeek.Avalonia.Localization?style=flat-square)](https://github.com/tifish/Jeek.Avalonia.Localization/blob/main/LICENSE)

English | [简体中文](https://github.com/tifish/Jeek.Avalonia.Localization/blob/main/README.zh-CN.md)

Lightweight, **Native AOT-safe** string localization library for **Avalonia 12+** with live runtime language switching, built-in **TSV / CSV / JSON / ResX** localizers, and a bundled **incremental Roslyn source generator**.

![Live runtime language switching, parameterized formatting, plurals, and RTL FlowDirection demo](https://raw.githubusercontent.com/tifish/Jeek.Avalonia.Localization/main/assets/demo.gif)

## Why Jeek.Avalonia.Localization?

| Capability | Jeek.Avalonia.Localization | Traditional `.resx` | Framework-bound i18n |
| :--- | :---: | :---: | :---: |
| Avalonia 12+ & Native AOT / Trimming safe | Yes (zero reflection) | Partial (satellite DLLs) | Varies |
| Live XAML & code language switching | Yes | Restart / manual wrapper | Yes |
| Single-file side-by-side TSV / CSV (`Languages.tab` / `.csv`) | Yes (also JSON & ResX) | Multi-file XML | Usually `.resx` or JSON |
| Bundled incremental Source Generator (`LocKeys`) | Yes (~27ms on 1,500 keys) | `.Designer.cs` only | Separate package or none |
| Compile-time missing translation, placeholder & AXAML checks | Yes (`JLOC001–JLOC006`) | No | Rare |
| MVVM framework dependency | None | None | ReactiveUI / Prism |

## Installation

```bash
dotnet add package Jeek.Avalonia.Localization
```

Targets `net8.0`+ and Avalonia `12.x` (`[12.0.0, 13.0.0)`). The incremental source generator is bundled inside the same package with zero extra runtime dependencies.

## Features

- **Live language switching**: automatic UI-thread dispatch for XAML `{l:Localize}` (static keys, dynamic keys, parameterized arguments, `StringFormat`) and `{l:FlowDirection}` (RTL layout mirroring) bindings, plus `Localizer.LanguageChanged`.
- **Five built-in localizers**: `TabLocalizer` (TSV), `CsvLocalizer` (RFC 4180 CSV, quoted/multiline-safe, customizable delimiter), `JsonLocalizer` (flat & nested JSON objects with comments/trailing commas, AOT-safe via `JsonDocument`), `ResXLocalizer` (`ResourceManager`), and `CompositeLocalizer` (priority-layered multi-source overrides). Supports files, streams, and Avalonia `avares://` assets (`FromAsset` / `FromAssets`).
- **Culture, RTL & per-key fallback**: BCP-47 hierarchy (for example, `zh-TW` → `zh` → `FallbackLanguage`), `Localizer.CurrentCulture`, and `Localizer.FlowDirection`.
- **Safe formatting & plurals**: `Localizer.Get(key, args)`, interpolated `Localizer.Format($"{count:N0} items")`, and `Localizer.GetPlural(key, count)` (`.Zero` / `.One` / `.Other`) with automatic `FormatException` recovery.
- **Language metadata & diagnostics**: `DisplayLanguages`, `AvailableLanguages` (`Code`, `NativeName`, `DisplayName`), `TryGet`, `MissingKey` event, and `MissingKeyBehavior`.
- **Incremental source generator**: emits strongly-typed `LocKeys` constants with XML doc previews and reports duplicate keys, missing translations, and format placeholder mismatches at compile time.

## Quick Start

### 1. Prepare language files

**Option A — Single-file TSV (`Languages.tab`)** (ideal for diffing, spreadsheets, and AI-assisted maintenance):

```tsv
	en	zh
Welcome	Welcome to Avalonia!	欢迎使用 Avalonia！
Greeting	Hello, {0}!	你好，{0}！
en	English	英语
zh	Chinese	中文
```

**Option B — Single-file CSV (`Languages.csv`)** (RFC 4180, opens directly in Excel / Google Sheets):

```csv
,en,zh
Welcome,"Welcome to Avalonia!","欢迎使用 Avalonia！"
Greeting,"Hello, {0}!","你好，{0}！"
en,English,英语
zh,Chinese,中文
```

**Option C — JSON directory (`Languages/en.json`, `Languages/zh.json`)** (supports both flat and nested objects, flattened with `.`):

```json
{
  "Welcome": "Welcome to Avalonia!",
  "Greeting": "Hello, {0}!",
  "Menu": {
    "File": { "Open": "Open" }
  },
  "en": "English",
  "zh": "Chinese"
}
```

### 2. Configure a localizer

```csharp
// TSV or CSV file (defaults to BaseDirectory/Languages.tab or Languages.csv)
Localizer.SetLocalizer(new TabLocalizer());
Localizer.SetLocalizer(new CsvLocalizer()); // optional custom delimiter: new CsvLocalizer(delimiter: ';')

// From Avalonia resources (avares://) or embedded streams (single-file & Native AOT friendly)
Localizer.SetLocalizer(TabLocalizer.FromAsset(new Uri("avares://MyApp/Assets/Languages.tab")));
Localizer.SetLocalizer(CsvLocalizer.FromAsset(new Uri("avares://MyApp/Assets/Languages.csv")));
Localizer.SetLocalizer(new TabLocalizer(
    () => assembly.GetManifestResourceStream("MyApp.Languages.tab")!));

// JSON directory (defaults to BaseDirectory/Languages) or Avalonia assets
Localizer.SetLocalizer(new JsonLocalizer());

// Layered / modular localizer (app overrides > control library defaults)
Localizer.SetLocalizer(new CompositeLocalizer(
    new TabLocalizer("AppLanguages.tab"),
    TabLocalizer.FromAsset(new Uri("avares://MyControls/Assets/Languages.tab"))));

// ResX ResourceManager
Localizer.SetLocalizer(new ResXLocalizer(
    Resources.ResourceManager,
    ["en", "zh"],
    culture => Resources.Culture = culture));
```

### 3. Use in AXAML

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:l="using:Jeek.Avalonia.Localization"
        FlowDirection="{l:FlowDirection}">
    <StackPanel>
        <!-- Static key & outer StringFormat -->
        <Label Content="{l:Localize Welcome}" />
        <Label Content="{l:Localize Username, StringFormat='{}{0}:'}" />

        <!-- Dynamic key binding -->
        <Label Content="{l:Localize {Binding TitleKey}}" />

        <!-- Parameterized formatting (positional or named Arg0..Arg3, static or bound) -->
        <Label Content="{l:Localize Greeting, {Binding UserName}}" />
        <Label Content="{l:Localize ProgressFormat, Arg0={Binding Done}, Arg1={Binding Total}}" />

        <!-- Arbitrary argument count via property-element syntax -->
        <Label>
            <Label.Content>
                <l:Localize Key="ProgressFormat">
                    <Binding Path="Done" />
                    <Binding Path="Total" />
                </l:Localize>
            </Label.Content>
        </Label>

        <!-- Language selector -->
        <ComboBox ItemsSource="{x:Static l:Localizer.DisplayLanguages}"
                  SelectedIndex="{Binding LanguageIndex}" />
    </StackPanel>
</Window>
```

### 4. Use in code

```csharp
// Switch language
Localizer.FallbackLanguage = "en";
Localizer.Language = "zh-CN"; // automatically resolves zh-CN -> zh -> en

// Read and format strings
var text = Localizer.Get("Welcome");
var greeting = Localizer.Get("Greeting", "Alice");

// Interpolated string lookup (looks up "{0:N0} items", falls back to formatting original template)
var countText = Localizer.Format($"{count:N0} items");

// Lightweight pluralization (resolves Item.Zero / Item.One / Item.Other -> Item, passing count as {0})
var pluralText = Localizer.GetPlural("Item", count);

if (Localizer.TryGet("OptionalKey", out var optional)) { ... }

// Hot-reload after editing files
Localizer.Reload();

// Inspect native names & handle missing keys
if (Localizer.Current is BaseLocalizer baseLocalizer)
{
    var items = baseLocalizer.AvailableLanguages; // Code, NativeName, DisplayName
    baseLocalizer.MissingKey += (_, e) => Console.WriteLine($"Missing: {e.Language}:{e.Key}");
    baseLocalizer.MissingKeyBehavior = MissingKeyBehavior.ReturnKey;
}
```

### 5. Strongly-typed keys (optional source generator)

Add `Languages.tab`, `Languages.csv`, or `Languages/*.json` as `AdditionalFiles` in your `.csproj`:

```xml
<ItemGroup>
  <AdditionalFiles Include="..\bin\Data\Languages.tab" Link="Data\Languages.tab" />
  <!-- Or CSV:  <AdditionalFiles Include="Languages.csv" /> -->
  <!-- Or JSON: <AdditionalFiles Include="Languages\*.json" /> -->
</ItemGroup>
```

The bundled incremental generator emits `LocKeys` under `RootNamespace` with XML doc summaries:

```csharp
var text = Localizer.Get(LocKeys.Welcome);
```

- **Optional MSBuild properties**:
  - `JeekLocalizationGenerateKeys` (`true` / `false`)
  - `JeekLocalizationNamespace` (defaults to `RootNamespace`)
  - `JeekLocalizationClassName` (defaults to `LocKeys`)
  - `JeekLocalizationAccessibility` (`public` / `internal`)
  - `JeekLocalizationValidateXaml` (`true` / `false`, validates static `{l:Localize Key}` usages across `.axaml` files automatically)
  - `JeekLocalizationCsvDelimiter` (defaults to `,`, for example `;`)
  - `LocalizationSource` metadata on `AdditionalFiles` (`true` / `false`) for custom filenames.
- **Compile-time diagnostics**:
  - `JLOC001` (Error): Empty TSV/CSV file, missing language columns, or malformed CSV/JSON.
  - `JLOC002` (Warning): Duplicate localization key.
  - `JLOC003` (Warning): Missing translation for a language.
  - `JLOC004` (Warning): Mismatched `string.Format` placeholders across languages.
  - `JLOC005` (Warning): Key-to-identifier collision (resolved with numeric suffix).
  - `JLOC006` (Warning): Static localization key referenced in `.axaml` was not found in localization sources.

## Used in Production

Tested across 9 open-source Avalonia 12 + Native AOT desktop applications:

- [JeekWindowsOptimizer](https://github.com/tifish/JeekWindowsOptimizer) — Windows optimization suite (1,500+ keys)
- [JeekRemoteManager](https://github.com/tifish/JeekRemoteManager) — SSH / SFTP / VNC remote manager (600+ keys)
- [JeekPhoto](https://github.com/tifish/JeekPhoto) — Home photo server & desktop browser (`JeekPhoto` + `JeekPhotoViewer`)
- [JeekMusic](https://github.com/tifish/JeekMusic) — Local music player (embedded JSON + `Localizer.Format`)
- [JeekEasytierManager](https://github.com/tifish/JeekEasytierManager) — EasyTier mesh GUI manager
- [JeekTokenPlanUsage](https://github.com/tifish/JeekTokenPlanUsage) — AI token usage tray monitor
- [JeekNoteExplorer](https://github.com/tifish/JeekNoteExplorer) — Lightweight note explorer
- [JeekLauncher](https://github.com/tifish/JeekLauncher) — Quick app launcher
- [Helldivers2OneKeyStratagem](https://github.com/tifish/Helldivers2OneKeyStratagem) — Stratagem macro helper

## Origin & License

- Inspired by [Localizing using ResX | Avalonia Docs](https://docs.avaloniaui.net/docs/guides/implementation-guides/localizing) and [Avalonia UI Framework localization | Sakya's Homepage](https://www.sakya.it/wordpress/avalonia-ui-framework-localization/).
- Licensed under [MIT](https://github.com/tifish/Jeek.Avalonia.Localization/blob/main/LICENSE).
