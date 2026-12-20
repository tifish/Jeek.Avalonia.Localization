# Jeek.Avalonia.Localization

[![NuGet Version](https://img.shields.io/nuget/v/Jeek.Avalonia.Localization?style=flat-square)](https://www.nuget.org/packages/Jeek.Avalonia.Localization)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Jeek.Avalonia.Localization?style=flat-square)](https://www.nuget.org/packages/Jeek.Avalonia.Localization)
[![Publish to NuGet](https://github.com/tifish/Jeek.Avalonia.Localization/actions/workflows/publish.yml/badge.svg)](https://github.com/tifish/Jeek.Avalonia.Localization/actions/workflows/publish.yml)
[![License](https://img.shields.io/github/license/tifish/Jeek.Avalonia.Localization?style=flat-square)](https://github.com/tifish/Jeek.Avalonia.Localization/blob/main/LICENSE)

[English](README.md) | 简体中文

面向 **Avalonia 12+** 的轻量级、**Native AOT 安全**多语言库：支持运行时热切换、内置 **TSV / CSV / JSON / ResX** 本地化器，并随包集成**增量 Roslyn 源生成器**。

![运行时实时语言热切换、带参格式化、复数与 RTL 布局镜像演示](https://raw.githubusercontent.com/tifish/Jeek.Avalonia.Localization/main/assets/demo.gif)

## 为什么选择 Jeek.Avalonia.Localization？

| 能力 | Jeek.Avalonia.Localization | 传统 `.resx` | 绑定框架的 i18n 库 |
| :--- | :---: | :---: | :---: |
| Avalonia 12+ 与 Native AOT / 裁剪兼容 | 支持（零反射） | 部分（卫星程序集） | 视实现而定 |
| XAML 与代码运行时热切换 | 支持 | 需重启或手动封装 | 支持 |
| 单文件多列对照 TSV / CSV（`Languages.tab` / `.csv`） | 支持（同时支持 JSON 与 ResX） | 多份 XML | 通常仅 `.resx` 或 JSON |
| 内置增量源生成器（`LocKeys`） | 支持（1,500+ 键冷生成 ~27ms） | 仅 `.Designer.cs` | 需额外安装包或不支持 |
| 编译期缺翻译、占位符与 AXAML 键检查 | 支持（`JLOC001–JLOC006`） | 无 | 少见 |
| MVVM 框架依赖 | 无 | 无 | ReactiveUI / Prism |

## 安装

```bash
dotnet add package Jeek.Avalonia.Localization
```

支持 `net8.0`+ 与 Avalonia `12.x`（`[12.0.0, 13.0.0)`）。增量源生成器直接打包在同一个 NuGet 包内，无额外运行时依赖。

## 核心特性

- **运行时热切换**：XAML 中的 `{l:Localize}`（支持静态键、动态绑定键、带参格式化与 `StringFormat`）与 `{l:FlowDirection}`（RTL 布局镜像）自动在对应 UI 线程刷新，并触发 `Localizer.LanguageChanged`。
- **五种内置本地化器**：`TabLocalizer`（TSV）、`CsvLocalizer`（标准 RFC 4180 CSV，支持引号/多行单元格与自定义分隔符）、`JsonLocalizer`（支持扁平与嵌套 JSON 对象、注释与尾逗号，基于 `JsonDocument` 实现 AOT 安全）、`ResXLocalizer`（`ResourceManager`）与 `CompositeLocalizer`（多源按优先级叠加覆盖）。支持文件、流及 Avalonia `avares://` 资源（`FromAsset` / `FromAssets`）。
- **文化、RTL 与逐键回退**：遵循 BCP-47 回退链（例如 `zh-TW` → `zh` → `FallbackLanguage`），暴露 `Localizer.CurrentCulture` 与 `Localizer.FlowDirection`。
- **安全格式化与轻量复数**：提供 `Localizer.Get(key, args)`、插值 `Localizer.Format($"{count:N0} items")` 及 `Localizer.GetPlural(key, count)`（`.Zero` / `.One` / `.Other`），内置 `FormatException` 安全兜底。
- **语言元数据与缺失键处理**：提供 `DisplayLanguages`、`AvailableLanguages`（`Code`、`NativeName`、`DisplayName`）、`TryGet`、`MissingKey` 事件和 `MissingKeyBehavior`。
- **增量源生成器**：编译期生成带 XML 注释预览的强类型 `LocKeys` 常量，并自动检测重复键、缺失翻译和跨语言格式化占位符不一致。

## 快速上手

### 1. 准备语言文件

**方式 A — 单文件 TSV（`Languages.tab`）**（适合 Git Diff、Excel 编辑与 AI 协同维护）：

```tsv
	en	zh
Welcome	Welcome to Avalonia!	欢迎使用 Avalonia！
Greeting	Hello, {0}!	你好，{0}！
en	English	英语
zh	Chinese	中文
```

**方式 B — 单文件 CSV（`Languages.csv`）**（标准 RFC 4180，可在 Excel / Google Sheets 中双击直接打开）：

```csv
,en,zh
Welcome,"Welcome to Avalonia!","欢迎使用 Avalonia！"
Greeting,"Hello, {0}!","你好，{0}！"
en,English,英语
zh,Chinese,中文
```

**方式 C — JSON 目录（`Languages/en.json`、`Languages/zh.json`）**（同时支持扁平与嵌套对象，嵌套键自动以 `.` 展平）：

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

### 2. 配置本地化器

```csharp
// TSV 或 CSV 文件（默认读取 BaseDirectory/Languages.tab 或 Languages.csv）
Localizer.SetLocalizer(new TabLocalizer());
Localizer.SetLocalizer(new CsvLocalizer()); // 支持自定义分隔符：new CsvLocalizer(delimiter: ';')

// 从 Avalonia 资源（avares://）或嵌入流加载（适合单文件与 Native AOT 发布）
Localizer.SetLocalizer(TabLocalizer.FromAsset(new Uri("avares://MyApp/Assets/Languages.tab")));
Localizer.SetLocalizer(CsvLocalizer.FromAsset(new Uri("avares://MyApp/Assets/Languages.csv")));
Localizer.SetLocalizer(new TabLocalizer(
    () => assembly.GetManifestResourceStream("MyApp.Languages.tab")!));

// JSON 目录（默认读取 BaseDirectory/Languages）或 Avalonia 资源
Localizer.SetLocalizer(new JsonLocalizer());

// 多源分层叠加（主程序覆盖 > 控件库默认文案）
Localizer.SetLocalizer(new CompositeLocalizer(
    new TabLocalizer("AppLanguages.tab"),
    TabLocalizer.FromAsset(new Uri("avares://MyControls/Assets/Languages.tab"))));

// ResX ResourceManager
Localizer.SetLocalizer(new ResXLocalizer(
    Resources.ResourceManager,
    ["en", "zh"],
    culture => Resources.Culture = culture));
```

### 3. 在 AXAML 中使用

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:l="using:Jeek.Avalonia.Localization"
        FlowDirection="{l:FlowDirection}">
    <StackPanel>
        <!-- 静态键与外层 StringFormat -->
        <Label Content="{l:Localize Welcome}" />
        <Label Content="{l:Localize Username, StringFormat='{}{0}:'}" />

        <!-- 动态绑定键 -->
        <Label Content="{l:Localize {Binding TitleKey}}" />

        <!-- 带参格式化（支持位置参数或 Arg0..Arg3，静态值与绑定皆可） -->
        <Label Content="{l:Localize Greeting, {Binding UserName}}" />
        <Label Content="{l:Localize ProgressFormat, Arg0={Binding Done}, Arg1={Binding Total}}" />

        <!-- 任意数量参数（元素语法） -->
        <Label>
            <Label.Content>
                <l:Localize Key="ProgressFormat">
                    <Binding Path="Done" />
                    <Binding Path="Total" />
                </l:Localize>
            </Label.Content>
        </Label>

        <!-- 语言选择器 -->
        <ComboBox ItemsSource="{x:Static l:Localizer.DisplayLanguages}"
                  SelectedIndex="{Binding LanguageIndex}" />
    </StackPanel>
</Window>
```

### 4. 在 C# 代码中使用

```csharp
// 切换语言
Localizer.FallbackLanguage = "en";
Localizer.Language = "zh-CN"; // 自动回退解析 zh-CN -> zh -> en

// 读取与格式化字符串
var text = Localizer.Get("Welcome");
var greeting = Localizer.Get("Greeting", "Alice");

// 插值模板查表（以 "{0:N0} items" 为键查表，未命中时回退格式化原模板）
var countText = Localizer.Format($"{count:N0} items");

// 轻量复数辅助（依次解析 Item.Zero / Item.One / Item.Other -> Item，并将 count 作为 {0} 传入）
var pluralText = Localizer.GetPlural("Item", count);

if (Localizer.TryGet("OptionalKey", out var optional)) { ... }

// 修改语言文件后热重载
Localizer.Reload();

// 读取本地化语言名称与监听缺失键
if (Localizer.Current is BaseLocalizer baseLocalizer)
{
    var items = baseLocalizer.AvailableLanguages; // Code, NativeName, DisplayName
    baseLocalizer.MissingKey += (_, e) => Console.WriteLine($"Missing: {e.Language}:{e.Key}");
    baseLocalizer.MissingKeyBehavior = MissingKeyBehavior.ReturnKey;
}
```

### 5. 强类型 Key（可选源生成器）

在 `.csproj` 中将 `Languages.tab`、`Languages.csv` 或 `Languages/*.json` 添加为 `AdditionalFiles`：

```xml
<ItemGroup>
  <AdditionalFiles Include="..\bin\Data\Languages.tab" Link="Data\Languages.tab" />
  <!-- 或 CSV 文件：<AdditionalFiles Include="Languages.csv" /> -->
  <!-- 或 JSON 文件：<AdditionalFiles Include="Languages\*.json" /> -->
</ItemGroup>
```

内置增量生成器会在 `RootNamespace` 下生成带 XML 注释预览的 `LocKeys` 静态类：

```csharp
var text = Localizer.Get(LocKeys.Welcome);
```

- **可选 MSBuild 属性**：
  - `JeekLocalizationGenerateKeys`（`true` / `false`）
  - `JeekLocalizationNamespace`（默认取 `RootNamespace`）
  - `JeekLocalizationClassName`（默认 `LocKeys`）
  - `JeekLocalizationAccessibility`（`public` / `internal`）
  - `JeekLocalizationValidateXaml`（`true` / `false`，自动校验 `.axaml` 中的静态 `{l:Localize Key}`）
  - `JeekLocalizationCsvDelimiter`（默认 `,`，例如 `;`）
  - `AdditionalFiles` 的 `LocalizationSource` 元数据（`true` / `false`），用于显式包含或排除自定义文件名。
- **编译期诊断**：
  - `JLOC001`（Error）：TSV/CSV 文件为空、缺少语言列头或 CSV/JSON 语法错误。
  - `JLOC002`（Warning）：重复的本地化键。
  - `JLOC003`（Warning）：某语言缺少翻译。
  - `JLOC004`（Warning）：同一键在不同语言间的 `string.Format` 占位符不一致。
  - `JLOC005`（Warning）：键转换为 C# 标识符时发生冲突（自动追加数字后缀）。
  - `JLOC006`（Warning）：`.axaml` 中引用的静态本地化键在语言文件中不存在。

## 生产实践

已在 9 个开源 Avalonia 12 + Native AOT 桌面应用中投入使用：

- [JeekWindowsOptimizer](https://github.com/tifish/JeekWindowsOptimizer) — Windows 系统优化工具（1,500+ 条文案）
- [JeekRemoteManager](https://github.com/tifish/JeekRemoteManager) — SSH / SFTP / VNC 远程管理器（600+ 条文案）
- [JeekPhoto](https://github.com/tifish/JeekPhoto) — 家庭相册服务端与桌面浏览器（`JeekPhoto` + `JeekPhotoViewer`）
- [JeekMusic](https://github.com/tifish/JeekMusic) — 本地音乐播放器（嵌入 JSON + `Localizer.Format`）
- [JeekEasytierManager](https://github.com/tifish/JeekEasytierManager) — EasyTier 组网图形管理工具
- [JeekTokenPlanUsage](https://github.com/tifish/JeekTokenPlanUsage) — AI 套餐用量托盘监控
- [JeekNoteExplorer](https://github.com/tifish/JeekNoteExplorer) — 轻量级笔记资源管理器
- [JeekLauncher](https://github.com/tifish/JeekLauncher) — 快捷应用启动器
- [Helldivers2OneKeyStratagem](https://github.com/tifish/Helldivers2OneKeyStratagem) — 绝地潜兵 2 一键战略工具

## 来源与许可

- 灵感来源于 [Localizing using ResX | Avalonia Docs](https://docs.avaloniaui.net/docs/guides/implementation-guides/localizing) 与 [Avalonia UI Framework localization | Sakya's Homepage](https://www.sakya.it/wordpress/avalonia-ui-framework-localization/)。
- 基于 [MIT](https://github.com/tifish/Jeek.Avalonia.Localization/blob/main/LICENSE) 协议开源。
