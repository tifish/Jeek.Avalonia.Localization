using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Jeek.Avalonia.Localization.Generators;

internal readonly record struct GeneratorOptions(
    bool Enabled,
    string Namespace,
    string ClassName,
    string Accessibility,
    bool ValidateXaml,
    char CsvDelimiter
);

internal readonly record struct RawAdditionalFile(
    string Path,
    string Content
);

internal readonly record struct GeneratedKey(
    string Key,
    string Identifier,
    string Summary
);

internal readonly record struct LocalizationModel(
    bool HasSources,
    EquatableArray<string> SourceNames,
    EquatableArray<GeneratedKey> Keys,
    EquatableArray<DiagnosticInfo> Diagnostics
);

/// <summary>
/// Incremental source generator that reads <c>Languages.tab</c>, <c>Languages.csv</c>, and <c>Languages/*.json</c>
/// additional files, emits strongly-typed localization key constants, and reports duplicate keys,
/// missing translations, placeholder mismatches, and identifier collisions at compile time.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class LocalizationKeyGenerator : IIncrementalGenerator
{
    internal const string ParseStepName = "JeekLocalization_Parse";
    internal const string ModelStepName = "JeekLocalization_Model";
    internal const string AxamlStepName = "JeekLocalization_Axaml";
    internal const string GeneratorVersion = "12.6.0";

    private static readonly HashSet<string> ReservedObjectMemberNames = new(StringComparer.Ordinal)
    {
        "Equals",
        "GetHashCode",
        "GetType",
        "ReferenceEquals",
        "ToString",
        "Finalize",
        "MemberwiseClone",
    };

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var optionsProvider = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) =>
            {
                var global = provider.GlobalOptions;
                var enabled = true;
                if (global.TryGetValue("build_property.JeekLocalizationGenerateKeys", out var enabledRaw)
                    && string.Equals(enabledRaw.Trim(), "false", StringComparison.OrdinalIgnoreCase))
                {
                    enabled = false;
                }

                string? ns = null;
                if (global.TryGetValue("build_property.JeekLocalizationNamespace", out var customNs)
                    && !string.IsNullOrWhiteSpace(customNs))
                {
                    ns = customNs.Trim();
                }
                else if (global.TryGetValue("build_property.RootNamespace", out var rootNs)
                    && !string.IsNullOrWhiteSpace(rootNs))
                {
                    ns = rootNs.Trim();
                }

                var finalNamespace = string.IsNullOrWhiteSpace(ns)
                    ? "Jeek.Avalonia.Localization"
                    : SanitizeNamespace(ns!);

                var className = "LocKeys";
                if (global.TryGetValue("build_property.JeekLocalizationClassName", out var customClass)
                    && !string.IsNullOrWhiteSpace(customClass))
                {
                    className = SanitizeTypeIdentifier(customClass.Trim());
                }

                var accessibility = "public";
                if (global.TryGetValue("build_property.JeekLocalizationAccessibility", out var customAcc)
                    && string.Equals(customAcc.Trim(), "internal", StringComparison.OrdinalIgnoreCase))
                {
                    accessibility = "internal";
                }

                var validateXaml = true;
                if (global.TryGetValue("build_property.JeekLocalizationValidateXaml", out var validateRaw)
                    && string.Equals(validateRaw.Trim(), "false", StringComparison.OrdinalIgnoreCase))
                {
                    validateXaml = false;
                }

                var csvDelimiter = ',';
                if (global.TryGetValue("build_property.JeekLocalizationCsvDelimiter", out var delimRaw)
                    && !string.IsNullOrEmpty(delimRaw))
                {
                    csvDelimiter = delimRaw == "\\t" ? '\t' : delimRaw[0];
                }

                return new GeneratorOptions(enabled, finalNamespace, className, accessibility, validateXaml, csvDelimiter);
            });

        var csvDelimiterProvider = optionsProvider.Select(static (o, _) => o.CsvDelimiter);

        var parsedFilesProvider = context.AdditionalTextsProvider
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Where(static pair => IsLocalizationFile(pair.Left.Path, pair.Right.GetOptions(pair.Left)))
            .Select(static (pair, ct) =>
            {
                var text = pair.Left.GetText(ct)?.ToString();
                if (text == null)
                    return default(RawAdditionalFile?);

                return new RawAdditionalFile(pair.Left.Path, text);
            })
            .Where(static item => item.HasValue)
            .Combine(csvDelimiterProvider)
            .Select(static (pair, _) =>
            {
                var file = pair.Left!.Value;
                var csvDelimiter = pair.Right;
                if (file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    return LocalizationParser.ParseJson(file.Path, file.Content);
                if (file.Path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    return LocalizationParser.ParseCsv(file.Path, file.Content, csvDelimiter);
                return LocalizationParser.ParseTab(file.Path, file.Content);
            })
            .WithTrackingName(ParseStepName);

        var combinedProvider = parsedFilesProvider
            .Collect()
            .Combine(optionsProvider)
            .Select(static (pair, _) => BuildModel(pair.Left, pair.Right))
            .WithTrackingName(ModelStepName);

        context.RegisterSourceOutput(combinedProvider.Combine(optionsProvider), static (spc, pair) =>
        {
            var (model, options) = pair;
            if (!options.Enabled || !model.HasSources)
                return;

            foreach (var diagnostic in model.Diagnostics)
                spc.ReportDiagnostic(diagnostic.ToDiagnostic());

            var source = EmitSource(model, options);
            spc.AddSource($"{options.ClassName}.g.cs", source);
        });

        var axamlFilesProvider = context.AdditionalTextsProvider
            .Where(static text => text.Path.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase))
            .Select(static (text, ct) =>
            {
                var content = text.GetText(ct)?.ToString();
                if (content == null)
                    return default(RawAdditionalFile?);

                return new RawAdditionalFile(text.Path, content);
            })
            .Where(static item => item.HasValue)
            .Select(static (item, _) => AxamlKeyScanner.Scan(item!.Value.Path, item.Value.Content))
            .WithTrackingName(AxamlStepName);

        var knownKeysProvider = combinedProvider.Select(static (model, _) =>
        {
            if (!model.HasSources)
                return (HasSources: false, Keys: EquatableArray<string>.Empty);

            var builder = ImmutableArray.CreateBuilder<string>(model.Keys.Length);
            foreach (var entry in model.Keys)
                builder.Add(entry.Key);

            return (HasSources: true, Keys: new EquatableArray<string>(builder.ToImmutable()));
        });

        var validateXamlProvider = optionsProvider.Select(static (o, _) => o.Enabled && o.ValidateXaml);

        context.RegisterSourceOutput(
            knownKeysProvider.Combine(axamlFilesProvider.Collect()).Combine(validateXamlProvider),
            static (spc, triple) =>
            {
                var ((known, axamlFiles), shouldValidate) = triple;
                if (!shouldValidate || !known.HasSources || axamlFiles.IsDefaultOrEmpty)
                    return;

                var keySet = new HashSet<string>(known.Keys, StringComparer.Ordinal);
                foreach (var file in axamlFiles)
                {
                    foreach (var usage in file.Usages)
                    {
                        if (!keySet.Contains(usage.Key))
                        {
                            spc.ReportDiagnostic(
                                new DiagnosticInfo(
                                    "JLOC006",
                                    usage.Span,
                                    ImmutableArray.Create(usage.Key)
                                ).ToDiagnostic()
                            );
                        }
                    }
                }
            }
        );
    }

    private static bool IsLocalizationFile(string path, Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions options)
    {
        if (options.TryGetValue("build_metadata.AdditionalFiles.LocalizationSource", out var explicitFlag)
            && !string.IsNullOrWhiteSpace(explicitFlag))
        {
            return string.Equals(explicitFlag.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }

        var fileName = Path.GetFileName(path);
        if (string.Equals(fileName, "Languages.tab", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "Languages.csv", StringComparison.OrdinalIgnoreCase))
            return true;

        if (fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                var parentName = Path.GetFileName(dir);
                if (string.Equals(parentName, "Languages", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static LocalizationModel BuildModel(
        ImmutableArray<ParsedLocalizationFile> files,
        GeneratorOptions options)
    {
        if (!options.Enabled || files.IsDefaultOrEmpty)
        {
            return new LocalizationModel(
                HasSources: false,
                SourceNames: EquatableArray<string>.Empty,
                Keys: EquatableArray<GeneratedKey>.Empty,
                Diagnostics: EquatableArray<DiagnosticInfo>.Empty
            );
        }

        var sortedFiles = files.OrderBy(static f => f.FilePath, StringComparer.OrdinalIgnoreCase).ToList();
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var sourceNames = ImmutableArray.CreateBuilder<string>(sortedFiles.Count);

        var languages = new List<string>();
        var languageIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in sortedFiles)
        {
            sourceNames.Add(Path.GetFileName(file.FilePath));
            foreach (var diag in file.Diagnostics)
                diagnostics.Add(diag);

            foreach (var lang in file.Languages)
            {
                if (!string.IsNullOrWhiteSpace(lang) && !languageIndex.ContainsKey(lang))
                {
                    languageIndex[lang] = languages.Count;
                    languages.Add(lang);
                }
            }
        }

        var keyOrder = new List<string>();
        var keyRecords = new Dictionary<string, KeyRecord>(StringComparer.Ordinal);

        foreach (var file in sortedFiles)
        {
            var seenInFile = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in file.Entries)
            {
                if (!seenInFile.Add(entry.Key))
                {
                    diagnostics.Add(new DiagnosticInfo(
                        "JLOC002",
                        entry.Span,
                        ImmutableArray.Create(entry.Key)
                    ));
                }

                if (!keyRecords.TryGetValue(entry.Key, out var record))
                {
                    record = new KeyRecord(entry.Key, entry.Span, new string?[languages.Count]);
                    keyRecords[entry.Key] = record;
                    keyOrder.Add(entry.Key);
                }
                else
                {
                    record.EnsureCapacity(languages.Count);
                }

                for (var i = 0; i < file.Languages.Length; i++)
                {
                    var lang = file.Languages[i];
                    if (string.IsNullOrWhiteSpace(lang) || !languageIndex.TryGetValue(lang, out var targetIdx))
                        continue;

                    var value = i < entry.Values.Length ? entry.Values[i] : "";
                    record.Values[targetIdx] = value;
                    record.Spans[targetIdx] = entry.Span;
                }
            }
        }

        var previewLangIndex = SelectPreviewLanguageIndex(languages);
        var generatedKeys = ImmutableArray.CreateBuilder<GeneratedKey>(keyOrder.Count);
        var usedIdentifiers = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var key in keyOrder)
        {
            var record = keyRecords[key];

            // Validate missing translations and placeholder consistency.
            int[]? baselinePlaceholders = null;
            var placeholderMismatch = false;
            for (var i = 0; i < languages.Count; i++)
            {
                var val = record.Values[i];
                if (string.IsNullOrEmpty(val))
                {
                    var span = record.Spans[i] ?? record.FirstSpan;
                    diagnostics.Add(new DiagnosticInfo(
                        "JLOC003",
                        span,
                        ImmutableArray.Create(key, languages[i])
                    ));
                    continue;
                }

                var currentPlaceholders = LocalizationParser.ExtractPlaceholderIndices(val!);
                if (baselinePlaceholders == null)
                    baselinePlaceholders = currentPlaceholders;
                else if (!LocalizationParser.SequenceEquals(baselinePlaceholders, currentPlaceholders))
                    placeholderMismatch = true;
            }

            if (placeholderMismatch)
            {
                var detail = new StringBuilder();
                for (var i = 0; i < languages.Count; i++)
                {
                    var val = record.Values[i];
                    if (string.IsNullOrEmpty(val))
                        continue;

                    if (detail.Length > 0)
                        detail.Append("; ");
                    var set = LocalizationParser.ExtractPlaceholderIndices(val!);
                    detail.Append(languages[i])
                        .Append(": ")
                        .Append(LocalizationParser.FormatPlaceholderSet(set));
                }

                diagnostics.Add(new DiagnosticInfo(
                    "JLOC004",
                    record.FirstSpan,
                    ImmutableArray.Create(key, detail.ToString())
                ));
            }

            var rawIdentifier = SanitizeMemberIdentifier(key, options.ClassName);
            var logicalName = rawIdentifier.StartsWith("@", StringComparison.Ordinal)
                ? rawIdentifier.Substring(1)
                : rawIdentifier;

            var finalIdentifier = rawIdentifier;
            if (usedIdentifiers.TryGetValue(logicalName, out var existingKey))
            {
                var suffix = 2;
                while (true)
                {
                    var candidateLogical = logicalName + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                    if (!usedIdentifiers.ContainsKey(candidateLogical)
                        && !string.Equals(candidateLogical, options.ClassName, StringComparison.Ordinal))
                    {
                        logicalName = candidateLogical;
                        finalIdentifier = EscapeIfKeyword(candidateLogical);
                        break;
                    }

                    suffix++;
                }

                diagnostics.Add(new DiagnosticInfo(
                    "JLOC005",
                    record.FirstSpan,
                    ImmutableArray.Create(key, rawIdentifier, existingKey, finalIdentifier)
                ));
            }

            usedIdentifiers[logicalName] = key;

            var preview = GetPreviewText(record, previewLangIndex);
            generatedKeys.Add(new GeneratedKey(key, finalIdentifier, preview));
        }

        return new LocalizationModel(
            HasSources: true,
            SourceNames: sourceNames.ToImmutable(),
            Keys: generatedKeys.ToImmutable(),
            Diagnostics: diagnostics.ToImmutable()
        );
    }

    private static string EmitSource(LocalizationModel model, GeneratorOptions options)
    {
        var sb = new StringBuilder(Math.Max(512, model.Keys.Length * 96));
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        sb.Append("namespace ").Append(options.Namespace).AppendLine(";");
        sb.AppendLine();
        sb.Append("/// <summary>Strongly-typed localization keys generated from ");
        for (var i = 0; i < model.SourceNames.Length; i++)
        {
            if (i > 0)
                sb.Append(", ");
            sb.Append("<c>").Append(EscapeXml(model.SourceNames[i])).Append("</c>");
        }

        sb.AppendLine(".</summary>");
        sb.Append("[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Jeek.Avalonia.Localization.Generators\", \"")
            .Append(GeneratorVersion)
            .AppendLine("\")]");
        sb.Append(options.Accessibility)
            .Append(" static partial class ")
            .AppendLine(options.ClassName);
        sb.AppendLine("{");

        foreach (var entry in model.Keys)
        {
            if (!string.IsNullOrEmpty(entry.Summary))
            {
                sb.Append("    /// <summary>")
                    .Append(EscapeXml(entry.Summary))
                    .AppendLine("</summary>");
            }

            sb.Append("    public const string ")
                .Append(entry.Identifier)
                .Append(" = ")
                .Append(SymbolDisplay.FormatLiteral(entry.Key, quote: true))
                .AppendLine(";");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static int SelectPreviewLanguageIndex(List<string> languages)
    {
        for (var i = 0; i < languages.Count; i++)
        {
            if (string.Equals(languages[i], "en", StringComparison.OrdinalIgnoreCase))
                return i;
        }

        for (var i = 0; i < languages.Count; i++)
        {
            if (languages[i].StartsWith("en-", StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return languages.Count > 0 ? 0 : -1;
    }

    private static string GetPreviewText(KeyRecord record, int preferredIndex)
    {
        string? raw = null;
        if (preferredIndex >= 0 && preferredIndex < record.Values.Length)
            raw = record.Values[preferredIndex];

        if (string.IsNullOrEmpty(raw))
        {
            for (var i = 0; i < record.Values.Length; i++)
            {
                if (!string.IsNullOrEmpty(record.Values[i]))
                {
                    raw = record.Values[i];
                    break;
                }
            }
        }

        if (string.IsNullOrEmpty(raw))
            return "";

        var normalized = raw!.Replace("\\n", " ").Replace("\r", " ").Replace("\n", " ").Trim();
        if (normalized.Length > 120)
            normalized = normalized.Substring(0, 117) + "...";

        return normalized;
    }

    private static string EscapeXml(string text)
    {
        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");
    }

    private static string SanitizeNamespace(string value)
    {
        var parts = value.Split('.');
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i].Trim();
            if (part.Length == 0)
                continue;

            if (sb.Length > 0)
                sb.Append('.');
            sb.Append(SanitizeTypeIdentifier(part));
        }

        return sb.Length > 0 ? sb.ToString() : "Jeek.Avalonia.Localization";
    }

    private static string SanitizeTypeIdentifier(string value)
    {
        var sb = new StringBuilder(value.Length + 1);
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (i == 0 && !SyntaxFacts.IsIdentifierStartCharacter(ch))
            {
                sb.Append('_');
                if (SyntaxFacts.IsIdentifierPartCharacter(ch))
                    sb.Append(ch);
            }
            else if (SyntaxFacts.IsIdentifierPartCharacter(ch))
            {
                sb.Append(ch);
            }
            else
            {
                sb.Append('_');
            }
        }

        var id = sb.Length > 0 ? sb.ToString() : "LocKeys";
        return EscapeIfKeyword(id);
    }

    private static string SanitizeMemberIdentifier(string key, string className)
    {
        var id = SanitizeTypeIdentifier(key);
        var logical = id.StartsWith("@", StringComparison.Ordinal) ? id.Substring(1) : id;
        var cleanClass = className.StartsWith("@", StringComparison.Ordinal) ? className.Substring(1) : className;

        if (string.Equals(logical, cleanClass, StringComparison.Ordinal)
            || ReservedObjectMemberNames.Contains(logical))
        {
            logical += "_";
            return EscapeIfKeyword(logical);
        }

        return id;
    }

    private static string EscapeIfKeyword(string identifier)
    {
        return SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None
            ? "@" + identifier
            : identifier;
    }

    private sealed class KeyRecord
    {
        public string Key { get; }
        public SourceSpanInfo FirstSpan { get; }
        public string?[] Values { get; private set; }
        public SourceSpanInfo?[] Spans { get; private set; }

        public KeyRecord(string key, SourceSpanInfo firstSpan, string?[] values)
        {
            Key = key;
            FirstSpan = firstSpan;
            Values = values;
            Spans = new SourceSpanInfo?[values.Length];
        }

        public void EnsureCapacity(int count)
        {
            if (Values.Length >= count)
                return;

            var nextValues = new string?[count];
            var nextSpans = new SourceSpanInfo?[count];
            Array.Copy(Values, nextValues, Values.Length);
            Array.Copy(Spans, nextSpans, Spans.Length);
            Values = nextValues;
            Spans = nextSpans;
        }
    }
}
