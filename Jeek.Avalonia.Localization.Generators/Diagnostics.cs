using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Jeek.Avalonia.Localization.Generators;

internal static class Diagnostics
{
    private const string Category = "Jeek.Avalonia.Localization";

    public static readonly DiagnosticDescriptor InvalidFile = new(
        id: "JLOC001",
        title: "Invalid localization file",
        messageFormat: "{0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    public static readonly DiagnosticDescriptor DuplicateKey = new(
        id: "JLOC002",
        title: "Duplicate localization key",
        messageFormat: "Duplicate localization key '{0}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    public static readonly DiagnosticDescriptor MissingTranslation = new(
        id: "JLOC003",
        title: "Missing localization translation",
        messageFormat: "Localization key '{0}' is missing a translation for language '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    public static readonly DiagnosticDescriptor MismatchedPlaceholders = new(
        id: "JLOC004",
        title: "Mismatched format placeholders",
        messageFormat: "Localization key '{0}' has mismatched format placeholders across languages ({1})",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    public static readonly DiagnosticDescriptor IdentifierCollision = new(
        id: "JLOC005",
        title: "Localization identifier collision",
        messageFormat: "Localization key '{0}' collides with generated identifier '{1}' (already used by '{2}'); emitting '{3}' instead",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    public static readonly DiagnosticDescriptor MissingXamlKey = new(
        id: "JLOC006",
        title: "Missing localization key in AXAML",
        messageFormat: "Localization key '{0}' referenced in AXAML was not found in localization sources",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );
}

internal readonly record struct SourceSpanInfo(string FilePath, int Line, int StartColumn, int EndColumn)
{
    public Location ToLocation()
    {
        if (string.IsNullOrEmpty(FilePath))
            return Location.None;

        var line = Line < 0 ? 0 : Line;
        var startCol = StartColumn < 0 ? 0 : StartColumn;
        var endCol = EndColumn < startCol ? startCol : EndColumn;
        var textSpan = new TextSpan(0, 0);
        var lineSpan = new LinePositionSpan(
            new LinePosition(line, startCol),
            new LinePosition(line, endCol)
        );
        return Location.Create(FilePath, textSpan, lineSpan);
    }
}

internal readonly record struct DiagnosticInfo(
    string Id,
    SourceSpanInfo Span,
    EquatableArray<string> Arguments
)
{
    public Diagnostic ToDiagnostic()
    {
        var descriptor = Id switch
        {
            "JLOC001" => Diagnostics.InvalidFile,
            "JLOC002" => Diagnostics.DuplicateKey,
            "JLOC003" => Diagnostics.MissingTranslation,
            "JLOC004" => Diagnostics.MismatchedPlaceholders,
            "JLOC005" => Diagnostics.IdentifierCollision,
            "JLOC006" => Diagnostics.MissingXamlKey,
            _ => Diagnostics.InvalidFile,
        };

        var args = new object[Arguments.Length];
        for (var i = 0; i < args.Length; i++)
            args[i] = Arguments[i];

        return Diagnostic.Create(descriptor, Span.ToLocation(), args);
    }
}
