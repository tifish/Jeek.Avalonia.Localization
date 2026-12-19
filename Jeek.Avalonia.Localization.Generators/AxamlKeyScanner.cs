using System.Collections.Immutable;

namespace Jeek.Avalonia.Localization.Generators;

internal readonly record struct AxamlKeyUsage(
    string Key,
    SourceSpanInfo Span
);

internal readonly record struct ParsedAxamlFile(
    string FilePath,
    EquatableArray<AxamlKeyUsage> Usages
);

/// <summary>
/// Lightweight, zero-dependency scanner that extracts static localization keys from AXAML
/// <c>{prefix:Localize Key}</c> markup extensions and <c>&lt;prefix:Localize Key="..."&gt;</c> elements,
/// skipping XML comments and dynamic/markup expressions such as <c>{Binding ...}</c> or <c>{x:Static ...}</c>.
/// </summary>
internal static class AxamlKeyScanner
{
    public static ParsedAxamlFile Scan(string filePath, string content)
    {
        if (string.IsNullOrEmpty(content)
            || content.IndexOf("Localize", StringComparison.Ordinal) < 0)
        {
            return new ParsedAxamlFile(filePath, EquatableArray<AxamlKeyUsage>.Empty);
        }

        var usages = ImmutableArray.CreateBuilder<AxamlKeyUsage>();
        var i = 0;
        var line = 0;
        var col = 0;

        char Advance()
        {
            var ch = content[i++];
            if (ch == '\n')
            {
                line++;
                col = 0;
            }
            else
            {
                col++;
            }

            return ch;
        }

        void AdvanceBy(int count)
        {
            for (var k = 0; k < count && i < content.Length; k++)
                Advance();
        }

        bool StartsWithAt(int index, string token)
        {
            if (index + token.Length > content.Length)
                return false;

            for (var k = 0; k < token.Length; k++)
            {
                if (content[index + k] != token[k])
                    return false;
            }

            return true;
        }

        while (i < content.Length)
        {
            // Skip XML comments <!-- ... -->
            if (content[i] == '<' && StartsWithAt(i, "<!--"))
            {
                AdvanceBy(4);
                while (i < content.Length && !StartsWithAt(i, "-->"))
                    Advance();
                if (i < content.Length)
                    AdvanceBy(3);
                continue;
            }

            // Element syntax: <prefix:Localize ... Key="SomeKey" ...>
            if (content[i] == '<' && i + 1 < content.Length && IsXmlNameStart(content[i + 1]))
            {
                var probe = i + 1;
                while (probe < content.Length && IsXmlPrefixChar(content[probe]))
                    probe++;

                if (probe < content.Length && content[probe] == ':')
                {
                    var localStart = probe + 1;
                    var matchedLen = MatchLocalizeName(content, localStart);
                    if (matchedLen > 0)
                    {
                        var afterName = localStart + matchedLen;
                        if (afterName < content.Length && (char.IsWhiteSpace(content[afterName]) || content[afterName] == '/' || content[afterName] == '>'))
                        {
                            AdvanceBy(afterName - i);
                            ScanElementTagForKey(content, filePath, ref i, ref line, ref col, usages);
                            continue;
                        }
                    }
                }
            }

            // Markup extension syntax: {prefix:Localize ...}
            if (content[i] == '{')
            {
                // Escaped brace {} at start of XAML attribute is literal, skip.
                if (i + 1 < content.Length && content[i + 1] == '}')
                {
                    AdvanceBy(2);
                    continue;
                }

                var probe = i + 1;
                while (probe < content.Length && char.IsWhiteSpace(content[probe]))
                    probe++;

                var prefixStart = probe;
                while (probe < content.Length && IsXmlPrefixChar(content[probe]))
                    probe++;

                if (probe > prefixStart && probe < content.Length && content[probe] == ':')
                {
                    var localStart = probe + 1;
                    var matchedLen = MatchLocalizeName(content, localStart);
                    if (matchedLen > 0)
                    {
                        var afterName = localStart + matchedLen;
                        if (afterName < content.Length && char.IsWhiteSpace(content[afterName]))
                        {
                            AdvanceBy(afterName - i);
                            ScanMarkupExtensionForKey(content, filePath, ref i, ref line, ref col, usages);
                            continue;
                        }
                    }
                }
            }

            Advance();
        }

        return new ParsedAxamlFile(filePath, usages.ToImmutable());
    }

    private static void ScanMarkupExtensionForKey(
        string content,
        string filePath,
        ref int i,
        ref int line,
        ref int col,
        ImmutableArray<AxamlKeyUsage>.Builder usages)
    {
        SkipWs(content, ref i, ref line, ref col);
        if (i >= content.Length || content[i] == '}')
            return;

        // Dynamic/nested markup extension as first positional arg, e.g. {l:Localize {Binding Key}} or {l:Localize {x:Static ...}}
        if (content[i] == '{')
            return;

        // Check for named parameter (e.g. Key=Welcome or KeyBinding={Binding K})
        var lookahead = i;
        while (lookahead < content.Length && IsXmlPrefixChar(content[lookahead]))
            lookahead++;

        var afterIdent = lookahead;
        while (afterIdent < content.Length && char.IsWhiteSpace(content[afterIdent]))
            afterIdent++;

        if (afterIdent < content.Length && content[afterIdent] == '=')
        {
            var propName = content.Substring(i, lookahead - i);
            if (!string.Equals(propName, "Key", StringComparison.Ordinal))
            {
                // Keep scanning remaining comma-separated arguments for Key=...
                ScanMarkupForNamedKey(content, filePath, ref i, ref line, ref col, usages);
                return;
            }

            AdvanceTo(content, afterIdent + 1, ref i, ref line, ref col);
            SkipWs(content, ref i, ref line, ref col);
            if (i >= content.Length || content[i] == '{')
                return;
        }

        TryReadMarkupKeyToken(content, filePath, ref i, ref line, ref col, usages);
    }

    private static void ScanMarkupForNamedKey(
        string content,
        string filePath,
        ref int i,
        ref int line,
        ref int col,
        ImmutableArray<AxamlKeyUsage>.Builder usages)
    {
        var depth = 0;
        while (i < content.Length)
        {
            var ch = content[i];
            if (ch == '{')
            {
                depth++;
                Step(content, ref i, ref line, ref col);
            }
            else if (ch == '}')
            {
                if (depth == 0)
                    return;
                depth--;
                Step(content, ref i, ref line, ref col);
            }
            else if (ch == ',' && depth == 0)
            {
                Step(content, ref i, ref line, ref col);
                SkipWs(content, ref i, ref line, ref col);
                var start = i;
                var end = start;
                while (end < content.Length && IsXmlPrefixChar(content[end]))
                    end++;
                var eq = end;
                while (eq < content.Length && char.IsWhiteSpace(content[eq]))
                    eq++;

                if (eq < content.Length && content[eq] == '='
                    && string.Equals(content.Substring(start, end - start), "Key", StringComparison.Ordinal))
                {
                    AdvanceTo(content, eq + 1, ref i, ref line, ref col);
                    SkipWs(content, ref i, ref line, ref col);
                    if (i < content.Length && content[i] != '{')
                        TryReadMarkupKeyToken(content, filePath, ref i, ref line, ref col, usages);
                    return;
                }
            }
            else
            {
                Step(content, ref i, ref line, ref col);
            }
        }
    }

    private static void TryReadMarkupKeyToken(
        string content,
        string filePath,
        ref int i,
        ref int line,
        ref int col,
        ImmutableArray<AxamlKeyUsage>.Builder usages)
    {
        if (i >= content.Length || content[i] == '}' || content[i] == ',' || content[i] == '{')
            return;

        // Quoted key inside markup extension: 'Some Key' or &apos;Some Key&apos;
        if (content[i] == '\'' || StartsWith(content, i, "&apos;"))
        {
            var isEntity = content[i] == '&';
            AdvanceTo(content, i + (isEntity ? 6 : 1), ref i, ref line, ref col);
            var keyLine = line;
            var keyCol = col;
            var start = i;
            while (i < content.Length)
            {
                if (isEntity && StartsWith(content, i, "&apos;"))
                    break;
                if (!isEntity && content[i] == '\'')
                    break;
                Step(content, ref i, ref line, ref col);
            }

            var key = UnescapeXmlEntities(content.Substring(start, i - start));
            if (!string.IsNullOrEmpty(key) && !key.StartsWith("{", StringComparison.Ordinal))
            {
                usages.Add(new AxamlKeyUsage(
                    key,
                    new SourceSpanInfo(filePath, keyLine, keyCol, keyCol + key.Length)
                ));
            }

            return;
        }

        // Unquoted static key token up to comma, closing brace, quote (attribute end), or whitespace
        var tokenLine = line;
        var tokenCol = col;
        var tokenStart = i;
        while (i < content.Length)
        {
            var ch = content[i];
            if (ch == ',' || ch == '}' || ch == '"' || ch == '\'' || char.IsWhiteSpace(ch))
                break;
            Step(content, ref i, ref line, ref col);
        }

        var rawKey = content.Substring(tokenStart, i - tokenStart);
        if (!string.IsNullOrEmpty(rawKey)
            && !rawKey.StartsWith("{", StringComparison.Ordinal)
            && rawKey.IndexOf('=') < 0)
        {
            usages.Add(new AxamlKeyUsage(
                UnescapeXmlEntities(rawKey),
                new SourceSpanInfo(filePath, tokenLine, tokenCol, tokenCol + rawKey.Length)
            ));
        }
    }

    private static void ScanElementTagForKey(
        string content,
        string filePath,
        ref int i,
        ref int line,
        ref int col,
        ImmutableArray<AxamlKeyUsage>.Builder usages)
    {
        while (i < content.Length)
        {
            SkipWs(content, ref i, ref line, ref col);
            if (i >= content.Length || content[i] == '>' || content[i] == '/')
                return;

            var attrStart = i;
            while (i < content.Length && (IsXmlPrefixChar(content[i]) || content[i] == ':'))
                Step(content, ref i, ref line, ref col);

            var attrName = content.Substring(attrStart, i - attrStart);
            SkipWs(content, ref i, ref line, ref col);
            if (i >= content.Length || content[i] != '=')
            {
                if (i < content.Length)
                    Step(content, ref i, ref line, ref col);
                continue;
            }

            Step(content, ref i, ref line, ref col); // skip '='
            SkipWs(content, ref i, ref line, ref col);
            if (i >= content.Length || (content[i] != '"' && content[i] != '\''))
                continue;

            var quote = content[i];
            Step(content, ref i, ref line, ref col);
            var valLine = line;
            var valCol = col;
            var valStart = i;
            while (i < content.Length && content[i] != quote)
                Step(content, ref i, ref line, ref col);

            var val = UnescapeXmlEntities(content.Substring(valStart, i - valStart));
            if (i < content.Length)
                Step(content, ref i, ref line, ref col);

            if (string.Equals(attrName, "Key", StringComparison.Ordinal)
                && !string.IsNullOrEmpty(val)
                && !val.StartsWith("{", StringComparison.Ordinal))
            {
                usages.Add(new AxamlKeyUsage(
                    val,
                    new SourceSpanInfo(filePath, valLine, valCol, valCol + val.Length)
                ));
            }
        }
    }

    private static int MatchLocalizeName(string content, int start)
    {
        if (StartsWith(content, start, "LocalizeExtension"))
            return "LocalizeExtension".Length;
        if (StartsWith(content, start, "Localize"))
            return "Localize".Length;
        return 0;
    }

    private static bool StartsWith(string content, int index, string token)
    {
        if (index + token.Length > content.Length)
            return false;

        for (var k = 0; k < token.Length; k++)
        {
            if (content[index + k] != token[k])
                return false;
        }

        return true;
    }

    private static bool IsXmlNameStart(char ch) => char.IsLetter(ch) || ch == '_';

    private static bool IsXmlPrefixChar(char ch) => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' || ch == '.';

    private static void SkipWs(string content, ref int i, ref int line, ref int col)
    {
        while (i < content.Length && char.IsWhiteSpace(content[i]))
            Step(content, ref i, ref line, ref col);
    }

    private static void AdvanceTo(string content, int target, ref int i, ref int line, ref int col)
    {
        while (i < target && i < content.Length)
            Step(content, ref i, ref line, ref col);
    }

    private static void Step(string content, ref int i, ref int line, ref int col)
    {
        var ch = content[i++];
        if (ch == '\n')
        {
            line++;
            col = 0;
        }
        else
        {
            col++;
        }
    }

    private static string UnescapeXmlEntities(string value)
    {
        if (value.IndexOf('&') < 0)
            return value;

        return value
            .Replace("&apos;", "'")
            .Replace("&quot;", "\"")
            .Replace("&lt;", "<")
            .Replace("&gt;", ">")
            .Replace("&amp;", "&");
    }
}
