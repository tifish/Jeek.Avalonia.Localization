using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Jeek.Avalonia.Localization.Generators;

internal enum LocalizationFileKind
{
    Tab,
    Csv,
    Json,
}

internal readonly record struct RawTranslationEntry(
    string Key,
    EquatableArray<string> Values,
    SourceSpanInfo Span
);

internal readonly record struct ParsedLocalizationFile(
    string FilePath,
    LocalizationFileKind Kind,
    EquatableArray<string> Languages,
    EquatableArray<RawTranslationEntry> Entries,
    EquatableArray<DiagnosticInfo> Diagnostics
);

internal static class LocalizationParser
{
    public static ParsedLocalizationFile ParseTab(string filePath, string content)
    {
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var entries = ImmutableArray.CreateBuilder<RawTranslationEntry>();

        // Strip UTF-8 BOM if present.
        if (content.Length > 0 && content[0] == '\uFEFF')
            content = content.Substring(1);

        var lines = SplitLines(content);
        if (lines.Count == 0 || string.IsNullOrEmpty(lines[0]))
        {
            diagnostics.Add(new DiagnosticInfo(
                "JLOC001",
                new SourceSpanInfo(filePath, 0, 0, 0),
                ImmutableArray.Create($"Localization file '{Path.GetFileName(filePath)}' is empty.")
            ));
            return new ParsedLocalizationFile(
                filePath,
                LocalizationFileKind.Tab,
                EquatableArray<string>.Empty,
                EquatableArray<RawTranslationEntry>.Empty,
                diagnostics.ToImmutable()
            );
        }

        var headers = lines[0].Split('\t');
        if (headers.Length < 2)
        {
            diagnostics.Add(new DiagnosticInfo(
                "JLOC001",
                new SourceSpanInfo(filePath, 0, 0, lines[0].Length),
                ImmutableArray.Create($"Localization file '{Path.GetFileName(filePath)}' must declare at least one language column.")
            ));
            return new ParsedLocalizationFile(
                filePath,
                LocalizationFileKind.Tab,
                EquatableArray<string>.Empty,
                EquatableArray<RawTranslationEntry>.Empty,
                diagnostics.ToImmutable()
            );
        }

        var languages = ImmutableArray.CreateBuilder<string>(headers.Length - 1);
        for (var i = 1; i < headers.Length; i++)
            languages.Add(headers[i].Trim());

        var langCount = languages.Count;
        for (var lineIndex = 1; lineIndex < lines.Count; lineIndex++)
        {
            var line = lines[lineIndex];
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var columns = line.Split('\t');
            if (columns.Length == 0 || string.IsNullOrEmpty(columns[0]))
                continue;

            var key = columns[0];
            var values = ImmutableArray.CreateBuilder<string>(langCount);
            for (var c = 0; c < langCount; c++)
            {
                var raw = c + 1 < columns.Length ? columns[c + 1] : "";
                values.Add(raw);
            }

            entries.Add(new RawTranslationEntry(
                key,
                values.ToImmutable(),
                new SourceSpanInfo(filePath, lineIndex, 0, key.Length)
            ));
        }

        return new ParsedLocalizationFile(
            filePath,
            LocalizationFileKind.Tab,
            languages.ToImmutable(),
            entries.ToImmutable(),
            diagnostics.ToImmutable()
        );
    }

    public static ParsedLocalizationFile ParseCsv(string filePath, string content, char delimiter = ',')
    {
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var entries = ImmutableArray.CreateBuilder<RawTranslationEntry>();

        if (content.Length > 0 && content[0] == '\uFEFF')
            content = content.Substring(1);

        var rows = new List<(int Line, List<string> Fields)>();
        if (!TryParseCsvRows(content, delimiter, rows, out var errorMessage, out var errorLine, out var errorCol))
        {
            diagnostics.Add(new DiagnosticInfo(
                "JLOC001",
                new SourceSpanInfo(filePath, errorLine, errorCol, errorCol + 1),
                ImmutableArray.Create($"Invalid CSV in '{Path.GetFileName(filePath)}': {errorMessage}")
            ));
            return new ParsedLocalizationFile(
                filePath,
                LocalizationFileKind.Csv,
                EquatableArray<string>.Empty,
                EquatableArray<RawTranslationEntry>.Empty,
                diagnostics.ToImmutable()
            );
        }

        if (rows.Count == 0 || rows[0].Fields.Count == 0)
        {
            diagnostics.Add(new DiagnosticInfo(
                "JLOC001",
                new SourceSpanInfo(filePath, 0, 0, 0),
                ImmutableArray.Create($"Localization file '{Path.GetFileName(filePath)}' is empty.")
            ));
            return new ParsedLocalizationFile(
                filePath,
                LocalizationFileKind.Csv,
                EquatableArray<string>.Empty,
                EquatableArray<RawTranslationEntry>.Empty,
                diagnostics.ToImmutable()
            );
        }

        var headers = rows[0].Fields;
        if (headers.Count < 2)
        {
            diagnostics.Add(new DiagnosticInfo(
                "JLOC001",
                new SourceSpanInfo(filePath, rows[0].Line, 0, headers[0].Length),
                ImmutableArray.Create($"Localization file '{Path.GetFileName(filePath)}' must declare at least one language column.")
            ));
            return new ParsedLocalizationFile(
                filePath,
                LocalizationFileKind.Csv,
                EquatableArray<string>.Empty,
                EquatableArray<RawTranslationEntry>.Empty,
                diagnostics.ToImmutable()
            );
        }

        var languages = ImmutableArray.CreateBuilder<string>(headers.Count - 1);
        for (var i = 1; i < headers.Count; i++)
            languages.Add(headers[i].Trim());

        var langCount = languages.Count;
        for (var r = 1; r < rows.Count; r++)
        {
            var (lineIndex, fields) = rows[r];
            if (fields.Count == 0 || string.IsNullOrEmpty(fields[0]))
                continue;

            var key = fields[0];
            var values = ImmutableArray.CreateBuilder<string>(langCount);
            for (var c = 0; c < langCount; c++)
                values.Add(c + 1 < fields.Count ? fields[c + 1] : "");

            entries.Add(new RawTranslationEntry(
                key,
                values.ToImmutable(),
                new SourceSpanInfo(filePath, lineIndex, 0, key.Length)
            ));
        }

        return new ParsedLocalizationFile(
            filePath,
            LocalizationFileKind.Csv,
            languages.ToImmutable(),
            entries.ToImmutable(),
            diagnostics.ToImmutable()
        );
    }

    private static bool TryParseCsvRows(
        string content,
        char delimiter,
        List<(int Line, List<string> Fields)> rows,
        out string error,
        out int errorLine,
        out int errorCol)
    {
        error = "";
        errorLine = 0;
        errorCol = 0;

        if (content.Length == 0)
            return true;

        var currentRow = new List<string>();
        var field = new StringBuilder();
        var i = 0;
        var line = 0;
        var col = 0;
        var rowStartLine = 0;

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

        static bool IsBlank(List<string> fields)
        {
            for (var k = 0; k < fields.Count; k++)
            {
                if (!string.IsNullOrWhiteSpace(fields[k]))
                    return false;
            }

            return true;
        }

        while (i < content.Length)
        {
            if (currentRow.Count == 0)
                rowStartLine = line;

            field.Clear();
            if (content[i] == '"')
            {
                var quoteLine = line;
                var quoteCol = col;
                Advance();
                var closed = false;
                while (i < content.Length)
                {
                    var ch = Advance();
                    if (ch == '"')
                    {
                        if (i < content.Length && content[i] == '"')
                        {
                            field.Append('"');
                            Advance();
                        }
                        else
                        {
                            closed = true;
                            break;
                        }
                    }
                    else
                    {
                        field.Append(ch);
                    }
                }

                if (!closed)
                {
                    error = "Unterminated quoted field.";
                    errorLine = quoteLine;
                    errorCol = quoteCol;
                    return false;
                }

                currentRow.Add(field.ToString());

                while (i < content.Length && content[i] != delimiter && content[i] != '\r' && content[i] != '\n')
                {
                    if (!char.IsWhiteSpace(content[i]))
                    {
                        error = $"Unexpected character '{content[i]}' after closing quote.";
                        errorLine = line;
                        errorCol = col;
                        return false;
                    }

                    Advance();
                }
            }
            else
            {
                while (i < content.Length && content[i] != delimiter && content[i] != '\r' && content[i] != '\n')
                    field.Append(Advance());

                currentRow.Add(field.ToString());
            }

            if (i < content.Length && content[i] == delimiter)
            {
                Advance();
                if (i == content.Length)
                    currentRow.Add("");
                continue;
            }

            if (i < content.Length && content[i] == '\r')
            {
                Advance();
                if (i < content.Length && content[i] == '\n')
                    Advance();
            }
            else if (i < content.Length && content[i] == '\n')
            {
                Advance();
            }

            if (!IsBlank(currentRow))
                rows.Add((rowStartLine, currentRow));
            currentRow = new List<string>();
        }

        if (currentRow.Count > 0 && !IsBlank(currentRow))
            rows.Add((rowStartLine, currentRow));

        return true;
    }

    public static ParsedLocalizationFile ParseJson(string filePath, string content)
    {
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var entries = ImmutableArray.CreateBuilder<RawTranslationEntry>();
        var language = Path.GetFileNameWithoutExtension(filePath);
        if (string.IsNullOrWhiteSpace(language))
            language = "en";

        var reader = new SimpleJsonObjectReader(content);
        if (!reader.TryReadStringDictionary(entries, filePath, out var errorMessage, out var errorLine, out var errorCol))
        {
            diagnostics.Add(new DiagnosticInfo(
                "JLOC001",
                new SourceSpanInfo(filePath, errorLine, errorCol, errorCol + 1),
                ImmutableArray.Create($"Invalid JSON in '{Path.GetFileName(filePath)}': {errorMessage}")
            ));
            return new ParsedLocalizationFile(
                filePath,
                LocalizationFileKind.Json,
                ImmutableArray.Create(language),
                EquatableArray<RawTranslationEntry>.Empty,
                diagnostics.ToImmutable()
            );
        }

        return new ParsedLocalizationFile(
            filePath,
            LocalizationFileKind.Json,
            ImmutableArray.Create(language),
            entries.ToImmutable(),
            diagnostics.ToImmutable()
        );
    }

    public static int[] ExtractPlaceholderIndices(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0)
            return [];

        SortedSet<int>? indices = null;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '}')
            {
                if (i + 1 < text.Length && text[i + 1] == '}')
                    i++;
                continue;
            }

            if (ch != '{')
                continue;

            if (i + 1 < text.Length && text[i + 1] == '{')
            {
                i++;
                continue;
            }

            var j = i + 1;
            if (j >= text.Length || text[j] < '0' || text[j] > '9')
                continue;

            var value = 0;
            var overflow = false;
            while (j < text.Length && text[j] >= '0' && text[j] <= '9')
            {
                var digit = text[j] - '0';
                if (value > (int.MaxValue - digit) / 10)
                    overflow = true;
                else
                    value = (value * 10) + digit;
                j++;
            }

            if (!overflow && j < text.Length && (text[j] == '}' || text[j] == ',' || text[j] == ':'))
            {
                // Ensure the placeholder is eventually closed by a single '}'.
                var close = text.IndexOf('}', j);
                if (close >= 0)
                {
                    indices ??= new SortedSet<int>();
                    indices.Add(value);
                    i = close;
                }
            }
        }

        if (indices == null || indices.Count == 0)
            return [];

        var result = new int[indices.Count];
        indices.CopyTo(result);
        return result;
    }

    public static bool SequenceEquals(int[] left, int[] right)
    {
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
                return false;
        }

        return true;
    }

    public static string FormatPlaceholderSet(int[] indices)
    {
        if (indices.Length == 0)
            return "none";

        var sb = new StringBuilder();
        for (var i = 0; i < indices.Length; i++)
        {
            if (i > 0)
                sb.Append(", ");
            sb.Append('{').Append(indices[i].ToString(CultureInfo.InvariantCulture)).Append('}');
        }

        return sb.ToString();
    }

    private static List<string> SplitLines(string text)
    {
        var result = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                result.Add(text.Substring(start, i - start));
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                start = i + 1;
            }
            else if (text[i] == '\n')
            {
                result.Add(text.Substring(start, i - start));
                start = i + 1;
            }
        }

        if (start <= text.Length)
            result.Add(text.Substring(start));

        return result;
    }

    /// <summary>
    /// Minimal zero-dependency JSON parser for flat and nested string-to-string objects (matches JsonLocalizer).
    /// Supports nested objects flattened with <c>.</c>, standard escapes, surrogate pairs, UTF-8 BOM, comments, and trailing commas.
    /// </summary>
    private struct SimpleJsonObjectReader(string text)
    {
        private const int MaxDepth = 64;
        private readonly string _text = text;
        private int _pos;
        private int _line;
        private int _col;

        public bool TryReadStringDictionary(
            ImmutableArray<RawTranslationEntry>.Builder entries,
            string filePath,
            out string error,
            out int errorLine,
            out int errorCol)
        {
            error = "";
            errorLine = 0;
            errorCol = 0;

            if (_text.Length > 0 && _text[0] == '\uFEFF')
                Advance();

            if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                return false;

            if (!TryReadObject(entries, filePath, "", 0, out error, out errorLine, out errorCol))
                return false;

            if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                return false;

            if (_pos != _text.Length)
                return Fail("Unexpected trailing content after '}'.", out error, out errorLine, out errorCol);

            return true;
        }

        private bool TryReadObject(
            ImmutableArray<RawTranslationEntry>.Builder entries,
            string filePath,
            string prefix,
            int depth,
            out string error,
            out int errorLine,
            out int errorCol)
        {
            error = "";
            errorLine = 0;
            errorCol = 0;

            if (depth > MaxDepth)
                return Fail($"Maximum JSON nesting depth ({MaxDepth}) exceeded.", out error, out errorLine, out errorCol);

            if (!Consume('{'))
                return Fail("Expected '{' at start of JSON object.", out error, out errorLine, out errorCol);

            if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                return false;

            if (Consume('}'))
                return true;

            while (true)
            {
                if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                    return false;

                if (Peek() == '}')
                {
                    Advance();
                    break;
                }

                var keyLine = _line;
                var keyStartCol = _col;
                if (!TryReadString(out var key, out error))
                {
                    errorLine = _line;
                    errorCol = _col;
                    return false;
                }

                var keyEndCol = _col;
                if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                    return false;

                if (!Consume(':'))
                    return Fail("Expected ':' after property name.", out error, out errorLine, out errorCol);

                if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                    return false;

                var fullKey = string.IsNullOrEmpty(prefix) ? key : prefix + "." + key;

                if (Peek() == '{')
                {
                    if (!TryReadObject(entries, filePath, fullKey, depth + 1, out error, out errorLine, out errorCol))
                        return false;
                }
                else
                {
                    string value;
                    if (Peek() == '"')
                    {
                        if (!TryReadString(out value, out error))
                        {
                            errorLine = _line;
                            errorCol = _col;
                            return false;
                        }
                    }
                    else if (TryConsumeLiteral("null"))
                    {
                        value = "";
                    }
                    else
                    {
                        return Fail("Expected string or object value.", out error, out errorLine, out errorCol);
                    }

                    if (!string.IsNullOrEmpty(fullKey))
                    {
                        entries.Add(new RawTranslationEntry(
                            fullKey,
                            ImmutableArray.Create(value),
                            new SourceSpanInfo(filePath, keyLine, keyStartCol, keyEndCol)
                        ));
                    }
                }

                if (!TrySkipWhitespaceAndComments(out error, out errorLine, out errorCol))
                    return false;

                if (Consume(','))
                    continue;
                if (Consume('}'))
                    break;

                return Fail("Expected ',' or '}' after property value.", out error, out errorLine, out errorCol);
            }

            return true;
        }

        private bool TryReadString(out string result, out string error)
        {
            result = "";
            error = "";
            if (!Consume('"'))
            {
                error = "Expected '\"'.";
                return false;
            }

            var sb = new StringBuilder();
            while (_pos < _text.Length)
            {
                var ch = Advance();
                if (ch == '"')
                {
                    result = sb.ToString();
                    return true;
                }

                if (ch == '\\')
                {
                    if (_pos >= _text.Length)
                    {
                        error = "Unterminated escape sequence.";
                        return false;
                    }

                    var esc = Advance();
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > _text.Length)
                            {
                                error = "Incomplete unicode escape.";
                                return false;
                            }

                            var hex = _text.Substring(_pos, 4);
                            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                error = $"Invalid unicode escape '\\u{hex}'.";
                                return false;
                            }

                            for (var i = 0; i < 4; i++)
                                Advance();
                            sb.Append((char)code);
                            break;
                        default:
                            error = $"Invalid escape sequence '\\{esc}'.";
                            return false;
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }

            error = "Unterminated string literal.";
            return false;
        }

        private bool TrySkipWhitespaceAndComments(out string error, out int errorLine, out int errorCol)
        {
            error = "";
            errorLine = 0;
            errorCol = 0;

            while (_pos < _text.Length)
            {
                if (char.IsWhiteSpace(_text[_pos]))
                {
                    Advance();
                    continue;
                }

                if (_text[_pos] == '/' && _pos + 1 < _text.Length)
                {
                    if (_text[_pos + 1] == '/')
                    {
                        Advance();
                        Advance();
                        while (_pos < _text.Length && _text[_pos] != '\n')
                            Advance();
                        continue;
                    }

                    if (_text[_pos + 1] == '*')
                    {
                        var startLine = _line;
                        var startCol = _col;
                        Advance();
                        Advance();
                        var closed = false;
                        while (_pos + 1 < _text.Length)
                        {
                            if (_text[_pos] == '*' && _text[_pos + 1] == '/')
                            {
                                Advance();
                                Advance();
                                closed = true;
                                break;
                            }

                            Advance();
                        }

                        if (!closed)
                        {
                            error = "Unterminated block comment.";
                            errorLine = startLine;
                            errorCol = startCol;
                            return false;
                        }

                        continue;
                    }
                }

                break;
            }

            return true;
        }

        private char Peek() => _pos < _text.Length ? _text[_pos] : '\0';

        private bool Consume(char expected)
        {
            if (_pos < _text.Length && _text[_pos] == expected)
            {
                Advance();
                return true;
            }

            return false;
        }

        private bool TryConsumeLiteral(string literal)
        {
            if (_pos + literal.Length > _text.Length)
                return false;

            for (var i = 0; i < literal.Length; i++)
            {
                if (_text[_pos + i] != literal[i])
                    return false;
            }

            for (var i = 0; i < literal.Length; i++)
                Advance();
            return true;
        }

        private char Advance()
        {
            var ch = _text[_pos++];
            if (ch == '\n')
            {
                _line++;
                _col = 0;
            }
            else
            {
                _col++;
            }

            return ch;
        }

        private readonly bool Fail(string message, out string error, out int line, out int col)
        {
            error = message;
            line = _line;
            col = _col;
            return false;
        }
    }
}
