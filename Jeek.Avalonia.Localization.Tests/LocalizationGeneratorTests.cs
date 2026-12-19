using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Jeek.Avalonia.Localization.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Jeek.Avalonia.Localization.Tests;

public class LocalizationGeneratorTests
{
    [Fact]
    public void GeneratesStronglyTypedKeys_FromTabFile()
    {
        var tab = "\ten\tzh\n"
            + "Welcome\tWelcome to Avalonia!\t欢迎！\n"
            + "Menu.File-Open\tOpen <File> & Edit\t打开\n"
            + "123Start\tNumeric start\t数字开头\n"
            + "class\tKeyword key\t关键字\n"
            + "ToString\tObject member\t对象成员\n";

        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Data/Languages.tab", tab)],
            new Dictionary<string, string> { ["build_property.RootNamespace"] = "MyApp" }
        );

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText().ToString();
        Assert.Contains("namespace MyApp;", generated);
        Assert.Contains("public static partial class LocKeys", generated);
        Assert.Contains("/// <summary>Welcome to Avalonia!</summary>", generated);
        Assert.Contains("public const string Welcome = \"Welcome\";", generated);
        Assert.Contains("/// <summary>Open &lt;File&gt; &amp; Edit</summary>", generated);
        Assert.Contains("public const string Menu_File_Open = \"Menu.File-Open\";", generated);
        Assert.Contains("public const string _123Start = \"123Start\";", generated);
        Assert.Contains("public const string @class = \"class\";", generated);
        Assert.Contains("public const string ToString_ = \"ToString\";", generated);
    }

    [Fact]
    public void GeneratesNothing_WhenNoLocalizationAdditionalFiles()
    {
        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Data/Other.tab", "\ten\nKey\tVal\n")],
            new Dictionary<string, string> { ["build_property.RootNamespace"] = "MyApp" }
        );

        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.GeneratedTrees);
    }

    [Fact]
    public void ReportsDuplicateMissingPlaceholderAndCollisionDiagnostics()
    {
        var tab = "\ten\tzh\n"
            + "Dup\tOne\t一\n"
            + "Dup\tTwo\t二\n"
            + "Missing\tOnly En\t\n"
            + "ShortRow\tOnly En\n"
            + "FmtBad\tHello {0}, {1} items\t你好 {0}\n"
            + "FmtOk\tTotal: {0:N2} {{literal}} {1,-4}\t总计：{1} {{字面}} {0}\n"
            + "Foo.Bar\tA\t甲\n"
            + "Foo-Bar\tB\t乙\n";

        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Languages.tab", tab)]
        );

        Assert.Single(result.Diagnostics, d => d.Id == "JLOC002" && d.GetMessage().Contains("Dup"));
        Assert.Equal(2, result.Diagnostics.Count(d => d.Id == "JLOC003"));
        Assert.Single(result.Diagnostics, d => d.Id == "JLOC004" && d.GetMessage().Contains("FmtBad"));
        Assert.Single(result.Diagnostics, d => d.Id == "JLOC005" && d.GetMessage().Contains("Foo-Bar"));

        var generated = Assert.Single(result.GeneratedTrees).GetText().ToString();
        Assert.Contains("public const string Foo_Bar = \"Foo.Bar\";", generated);
        Assert.Contains("public const string Foo_Bar_2 = \"Foo-Bar\";", generated);
    }

    [Fact]
    public void ReportsError_OnEmptyTabFile()
    {
        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Languages.tab", "")]
        );

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal("JLOC001", error.Id);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
    }

    [Fact]
    public void MergesJsonFiles_InLanguagesDirectory()
    {
        var en = """
            {
              "Hello": "Hello {0}",
              "OnlyEn": "English only"
            }
            """;
        var zh = """
            {
              "Hello": "你好 {0}",
            }
            """;

        var result = RunGenerator(
            [
                new InMemoryAdditionalText("/app/Languages/en.json", en),
                new InMemoryAdditionalText("/app/Languages/zh.json", zh),
            ],
            new Dictionary<string, string>
            {
                ["build_property.JeekLocalizationNamespace"] = "Custom.Ns",
                ["build_property.JeekLocalizationClassName"] = "Strings",
                ["build_property.JeekLocalizationAccessibility"] = "internal",
            }
        );

        var missing = Assert.Single(result.Diagnostics);
        Assert.Equal("JLOC003", missing.Id);
        Assert.Contains("OnlyEn", missing.GetMessage());
        Assert.Contains("zh", missing.GetMessage());

        var generated = Assert.Single(result.GeneratedTrees).GetText().ToString();
        Assert.Contains("namespace Custom.Ns;", generated);
        Assert.Contains("internal static partial class Strings", generated);
        Assert.Contains("public const string Hello = \"Hello\";", generated);
        Assert.Contains("public const string OnlyEn = \"OnlyEn\";", generated);
    }

    [Fact]
    public void RespectsGenerateKeysFalse()
    {
        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Languages.tab", "\ten\nA\tB\n")],
            new Dictionary<string, string> { ["build_property.JeekLocalizationGenerateKeys"] = "false" }
        );

        Assert.Empty(result.GeneratedTrees);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void IncrementalCaching_ReusesOutputsWhenOnlyCSharpChanges()
    {
        var tab = new InMemoryAdditionalText("/app/Languages.tab", "\ten\tzh\nOk\tOK\t确定\n");
        var options = new InMemoryAnalyzerConfigOptionsProvider(
            new Dictionary<string, string> { ["build_property.RootNamespace"] = "MyApp" }
        );
        var generator = new LocalizationKeyGenerator().AsSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(
            generators: [generator],
            additionalTexts: [tab],
            optionsProvider: options,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true)
        );

        var compilation1 = CreateCompilation("class C { int X => 1; }");
        driver = (CSharpGeneratorDriver)driver.RunGenerators(compilation1);

        var compilation2 = compilation1.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class D { int Y => 2; }"));
        driver = (CSharpGeneratorDriver)driver.RunGenerators(compilation2);

        var runResult = driver.GetRunResult().Results[0];
        Assert.All(
            runResult.TrackedSteps[LocalizationKeyGenerator.ParseStepName].SelectMany(s => s.Outputs),
            output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason)
        );
        Assert.All(
            runResult.TrackedSteps[LocalizationKeyGenerator.ModelStepName].SelectMany(s => s.Outputs),
            output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason)
        );
    }

    [Fact]
    public void GeneratesStronglyTypedKeys_FromCsvFile()
    {
        var csv = ",en,zh\r\n"
            + "Greeting,\"Hello, {0}!\",\"你好，{0}！\"\r\n"
            + "Quote,\"Say \"\"Hi\"\"\",\"说 \"\"嗨\"\"\"\r\n"
            + "MultiLine,\"Line 1\r\nLine 2\",\"第一行\n第二行\"\r\n";

        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Data/Languages.csv", csv)],
            new Dictionary<string, string> { ["build_property.RootNamespace"] = "CsvApp" }
        );

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText().ToString();
        Assert.Contains("namespace CsvApp;", generated);
        Assert.Contains("/// <summary>Hello, {0}!</summary>", generated);
        Assert.Contains("public const string Greeting = \"Greeting\";", generated);
        Assert.Contains("public const string Quote = \"Quote\";", generated);
        Assert.Contains("public const string MultiLine = \"MultiLine\";", generated);
    }

    [Fact]
    public void ReportsCsvErrorsAndDiagnostics()
    {
        var badCsv = ",en,zh\nBroken,\"unterminated\n";
        var badResult = RunGenerator([new InMemoryAdditionalText("/app/Languages.csv", badCsv)]);
        var err = Assert.Single(badResult.Diagnostics);
        Assert.Equal("JLOC001", err.Id);
        Assert.Equal(DiagnosticSeverity.Error, err.Severity);

        var diagCsv = ",en,zh\n"
            + "Dup,One,一\n"
            + "Dup,Two,二\n"
            + "Missing,OnlyEn,\n"
            + "BadFmt,\"Hello, {0} {1}\",\"你好 {0}\"\n";
        var diagResult = RunGenerator([new InMemoryAdditionalText("/app/Languages.csv", diagCsv)]);
        Assert.Single(diagResult.Diagnostics, d => d.Id == "JLOC002");
        Assert.Single(diagResult.Diagnostics, d => d.Id == "JLOC003");
        Assert.Single(diagResult.Diagnostics, d => d.Id == "JLOC004");
    }

    [Fact]
    public void ValidatesAxamlStaticKeys_AndSkipsDynamicAndCommentedReferences()
    {
        var tab = "\ten\tzh\n"
            + "Welcome\tWelcome\t欢迎\n"
            + "Greeting\tHello, {0}\t你好，{0}\n";

        var axaml = """
            <Window xmlns="https://github.com/avaloniaui" xmlns:l="using:Jeek.Avalonia.Localization">
              <StackPanel>
                <Label Content="{l:Localize Welcome}" />
                <Label Content="{l:Localize Greeting, {Binding Name}}" />
                <Label Content="{l:Localize Key=Welcome}" />
                <Label Content="{l:Localize {Binding DynamicKey}}" />
                <Label Content="{l:Localize {x:Static local:LocKeys.Welcome}}" />
                <!-- <Label Content="{l:Localize CommentedMissing}" /> -->
                <Label Content="{l:Localize MissingSimple}" />
                <Label Content="{l:Localize MissingWithArg, {Binding Count}}" />
                <Label Content="{l:Localize Arg0={Binding X}, Key=MissingNamed}" />
                <Label>
                  <Label.Content>
                    <l:Localize Key="MissingElement" />
                  </Label.Content>
                </Label>
                <Label>
                  <Label.Content>
                    <l:Localize Key="{Binding IgnoredElementBinding}" />
                  </Label.Content>
                </Label>
              </StackPanel>
            </Window>
            """;

        var result = RunGenerator(
            [
                new InMemoryAdditionalText("/app/Data/Languages.tab", tab),
                new InMemoryAdditionalText("/app/Views/MainWindow.axaml", axaml),
            ]
        );

        var missing = result.Diagnostics.Where(d => d.Id == "JLOC006").ToList();
        Assert.Equal(4, missing.Count);
        Assert.Contains(missing, d => d.GetMessage().Contains("MissingSimple"));
        Assert.Contains(missing, d => d.GetMessage().Contains("MissingWithArg"));
        Assert.Contains(missing, d => d.GetMessage().Contains("MissingNamed"));
        Assert.Contains(missing, d => d.GetMessage().Contains("MissingElement"));
        Assert.DoesNotContain(missing, d => d.GetMessage().Contains("CommentedMissing"));

        // Can disable AXAML validation via MSBuild property
        var disabled = RunGenerator(
            [
                new InMemoryAdditionalText("/app/Data/Languages.tab", tab),
                new InMemoryAdditionalText("/app/Views/MainWindow.axaml", axaml),
            ],
            new Dictionary<string, string> { ["build_property.JeekLocalizationValidateXaml"] = "false" }
        );
        Assert.DoesNotContain(disabled.Diagnostics, d => d.Id == "JLOC006");
    }

    [Fact]
    public void SupportsCustomCsvDelimiterProperty()
    {
        var semiCsv = ";en;zh\nGreet;\"Hello; {0}\";\"你好；{0}\"\n";
        var result = RunGenerator(
            [new InMemoryAdditionalText("/app/Languages.csv", semiCsv)],
            new Dictionary<string, string> { ["build_property.JeekLocalizationCsvDelimiter"] = ";" }
        );

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText().ToString();
        Assert.Contains("public const string Greet = \"Greet\";", generated);
    }

    [Fact]
    public void IncrementalCaching_CachesAxamlScanWhenOnlyCSharpChanges()
    {
        var tab = new InMemoryAdditionalText("/app/Languages.tab", "\ten\tzh\nOk\tOK\t确定\n");
        var axaml = new InMemoryAdditionalText("/app/MainWindow.axaml", "<Window><Label Content=\"{l:Localize Ok}\" /></Window>");
        var generator = new LocalizationKeyGenerator().AsSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(
            generators: [generator],
            additionalTexts: [tab, axaml],
            optionsProvider: new InMemoryAnalyzerConfigOptionsProvider([]),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true)
        );

        var comp1 = CreateCompilation("class A {}");
        driver = (CSharpGeneratorDriver)driver.RunGenerators(comp1);
        var comp2 = comp1.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class B {}"));
        driver = (CSharpGeneratorDriver)driver.RunGenerators(comp2);

        var runResult = driver.GetRunResult().Results[0];
        Assert.All(
            runResult.TrackedSteps[LocalizationKeyGenerator.AxamlStepName].SelectMany(s => s.Outputs),
            output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason)
        );
    }

    [Fact]
    public void NestedJson_GeneratesFlattenedKeysAndValidatesAxamlAndDiagnostics()
    {
        var enJson = """
            {
              // Nested structure with comments and trailing comma
              "Menu": {
                "File": {
                  "Open": "Open {0}",
                  "Save": "Save",
                }
              }
            }
            """;
        var zhJson = """
            {
              /* Placeholder mismatch and missing key */
              "Menu": {
                "File": {
                  "Open": "打开 {0} ({1})",
                  "Save": null
                }
              }
            }
            """;
        var axaml = """
            <Window xmlns:l="using:Jeek.Avalonia.Localization">
              <StackPanel>
                <MenuItem Header="{l:Localize Menu.File.Open}" />
                <MenuItem Header="{l:Localize Menu.File.Save, StringFormat='{}{0}:'}" />
                <MenuItem Header="{l:Localize Menu.File.Missing}" />
              </StackPanel>
            </Window>
            """;

        var result = RunGenerator(
            [
                new InMemoryAdditionalText("/app/Languages/en.json", enJson),
                new InMemoryAdditionalText("/app/Languages/zh.json", zhJson),
                new InMemoryAdditionalText("/app/MainWindow.axaml", axaml),
            ],
            new Dictionary<string, string> { ["build_property.RootNamespace"] = "MyApp" }
        );

        var generated = result.GeneratedTrees.Single().GetText().ToString();
        Assert.Contains("public const string Menu_File_Open = \"Menu.File.Open\";", generated);
        Assert.Contains("public const string Menu_File_Save = \"Menu.File.Save\";", generated);

        var diagIds = result.Diagnostics.Select(d => d.Id).ToList();
        Assert.Contains("JLOC003", diagIds); // Menu.File.Save missing in zh
        Assert.Contains("JLOC004", diagIds); // Menu.File.Open placeholder mismatch
        var jloc006 = Assert.Single(result.Diagnostics.Where(d => d.Id == "JLOC006"));
        Assert.Contains("Menu.File.Missing", jloc006.GetMessage());
    }

    private static GeneratorDriverRunResult RunGenerator(
        IEnumerable<AdditionalText> additionalTexts,
        Dictionary<string, string>? globalOptions = null)
    {
        var compilation = CreateCompilation("");
        var generator = new LocalizationKeyGenerator();
        var driver = CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            additionalTexts: additionalTexts,
            optionsProvider: new InMemoryAnalyzerConfigOptionsProvider(globalOptions ?? [])
        );

        return driver.RunGenerators(compilation).GetRunResult();
    }

    private static CSharpCompilation CreateCompilation(string source)
    {
        return CSharpCompilation.Create(
            assemblyName: "TestAssembly",
            syntaxTrees: string.IsNullOrEmpty(source) ? [] : [CSharpSyntaxTree.ParseText(source)],
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );
    }

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        private readonly SourceText _text = SourceText.From(content, Encoding.UTF8);
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
    }

    private sealed class InMemoryAnalyzerConfigOptionsProvider(Dictionary<string, string> globalOptions)
        : AnalyzerConfigOptionsProvider
    {
        private static readonly AnalyzerConfigOptions Empty = new DictionaryAnalyzerConfigOptions([]);
        public override AnalyzerConfigOptions GlobalOptions { get; } = new DictionaryAnalyzerConfigOptions(globalOptions);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Empty;
    }

    private sealed class DictionaryAnalyzerConfigOptions(Dictionary<string, string> values)
        : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
        {
            return values.TryGetValue(key, out value);
        }
    }
}
