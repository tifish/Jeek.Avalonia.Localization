# Jeek.Avalonia.Localization

Lightweight string localization library for Avalonia 12+.

## Features

- Runtime language switching with automatic XAML updates (static and dynamically bound keys).
- Built-in localizers: `JsonLocalizer` (directory or stream, AOT-safe via `System.Text.Json` source generation), `TabLocalizer` (TSV file or stream), and `ResXLocalizer` (`ResourceManager`).
- BCP-47 culture hierarchy and per-key fallback (for example, `zh-TW` → `zh` → `FallbackLanguage`).
- Safe formatting (`Get(key, args)` and `Format($"...")`), `TryGet`, `MissingKey` event, and `MissingKeyBehavior`.
- `DisplayLanguages` (localized names) and `AvailableLanguages` (`Code`, `NativeName`, `DisplayName`).
- `INotifyPropertyChanged` support on `BaseLocalizer` and subscription preservation across `Localizer.SetLocalizer`.
- Thread-safe lazy loading and automatic UI-thread dispatch for XAML bindings.
- Incremental Roslyn source generator that emits strongly-typed `LocKeys` constants and checks for duplicate keys, missing translations, and placeholder mismatches at compile time.

## Usage

### 1. Prepare language files

`Languages/en.json`:

```json
{
  "Welcome": "Welcome to Avalonia!",
  "Greeting": "Hello, {0}!",
  "en": "English",
  "zh": "Chinese"
}
```

Or `Languages.tab` (tab-separated, first row lists language codes starting from column 2):

```tsv
	en	zh
Welcome	Welcome to Avalonia!	欢迎使用 Avalonia！
en	English	英语
zh	Chinese	中文
```

### 2. Configure a localizer

```csharp
// JSON directory (defaults to AppDomain.CurrentDomain.BaseDirectory/Languages)
Localizer.SetLocalizer(new JsonLocalizer());

// JSON from embedded resources or streams (single-file friendly)
Localizer.SetLocalizer(new JsonLocalizer(new Dictionary<string, Func<Stream>>
{
    ["en"] = () => assembly.GetManifestResourceStream("MyApp.Languages.en.json")!,
    ["zh"] = () => assembly.GetManifestResourceStream("MyApp.Languages.zh.json")!,
}));

// TSV file or stream
Localizer.SetLocalizer(new TabLocalizer());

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
        xmlns:l="using:Jeek.Avalonia.Localization">
    <StackPanel>
        <!-- Static key -->
        <Label Content="{l:Localize Welcome}" />

        <!-- Dynamic key binding -->
        <Label Content="{l:Localize {Binding TitleKey}}" />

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
Localizer.Language = "zh-CN";

// Read and format strings
var text = Localizer.Get("Welcome");
var greeting = Localizer.Get("Greeting", "Alice");
var countText = Localizer.Format($"{count:N0} items"); // looks up "{0:N0} items", falls back to formatting original template
if (Localizer.TryGet("OptionalKey", out var optional)) { ... }

// Reload after editing files
Localizer.Reload();

// Inspect native names via BaseLocalizer
if (Localizer.Current is BaseLocalizer baseLocalizer)
{
    var items = baseLocalizer.AvailableLanguages; // Code, NativeName, DisplayName
    baseLocalizer.MissingKey += (_, e) => Console.WriteLine($"Missing: {e.Language}:{e.Key}");
    baseLocalizer.MissingKeyBehavior = MissingKeyBehavior.ReturnKey;
}
```

### 5. Strongly-typed keys (optional source generator)

Add `Languages.tab` or `Languages/*.json` as `AdditionalFiles` in your `.csproj`:

```xml
<ItemGroup>
  <AdditionalFiles Include="..\bin\Data\Languages.tab" Link="Data\Languages.tab" />
  <!-- Or JSON files: <AdditionalFiles Include="Languages\*.json" /> -->
</ItemGroup>
```

The incremental generator (bundled inside the NuGet package) emits a `LocKeys` static class under `RootNamespace` with XML doc summaries:

```csharp
var text = Localizer.Get(LocKeys.Welcome);
```

- **Optional MSBuild properties**:
  - `JeekLocalizationGenerateKeys` (`true` / `false`)
  - `JeekLocalizationNamespace` (defaults to `RootNamespace`)
  - `JeekLocalizationClassName` (defaults to `LocKeys`)
  - `JeekLocalizationAccessibility` (`public` / `internal`)
  - `LocalizationSource` metadata on an `AdditionalFiles` item (`true` / `false`) to explicitly include or exclude a custom filename.
- **Compile-time diagnostics**:
  - `JLOC001` (Error): Empty TSV file, missing language columns, or malformed JSON.
  - `JLOC002` (Warning): Duplicate localization key.
  - `JLOC003` (Warning): Missing translation for a language.
  - `JLOC004` (Warning): Mismatched `string.Format` placeholders across languages.
  - `JLOC005` (Warning): Key-to-identifier collision (resolved with numeric suffix).

## Origin

- Inspired by [Localizing using ResX | Avalonia Docs](https://docs.avaloniaui.net/docs/guides/implementation-guides/localizing) and [Avalonia UI Framework localization | Sakya's Homepage](https://www.sakya.it/wordpress/avalonia-ui-framework-localization/).
