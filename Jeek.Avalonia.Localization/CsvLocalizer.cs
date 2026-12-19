using System.Text;
using Avalonia.Platform;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Loads localized strings from an RFC 4180 CSV file or stream where the first row lists
/// language codes (starting from the second column) and subsequent rows contain key-value translations.
/// Supports quoted fields containing commas, escaped quotes (<c>""</c>), and embedded newlines,
/// as well as per-key fallback across parent cultures and <see cref="BaseLocalizer.FallbackLanguage"/>.
/// </summary>
public class CsvLocalizer : BaseLocalizer
{
    private readonly string? _csvFilePath;
    private readonly Func<Stream>? _csvStreamFactory;
    private readonly char _delimiter;

    private IReadOnlyDictionary<string, string[]> _languageStrings =
        new Dictionary<string, string[]>();
    private int[] _fallbackIndices = [];

    /// <summary>
    /// Initializes a new instance that loads translations from the specified CSV file.
    /// </summary>
    /// <param name="csvFilePath">
    /// Path to the CSV file. Defaults to <c>Languages.csv</c> under <see cref="AppDomain.BaseDirectory"/>.
    /// </param>
    /// <param name="delimiter">Field delimiter character. Defaults to <c>','</c>.</param>
    public CsvLocalizer(string csvFilePath = "", char delimiter = ',')
    {
        _csvFilePath =
            csvFilePath != ""
                ? csvFilePath
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Languages.csv");
        _delimiter = delimiter;
    }

    /// <summary>
    /// Initializes a new instance that loads translations from a stream factory (for example, an embedded resource).
    /// </summary>
    /// <param name="csvStreamFactory">A factory that opens the UTF-8 encoded CSV stream.</param>
    /// <param name="delimiter">Field delimiter character. Defaults to <c>','</c>.</param>
    public CsvLocalizer(Func<Stream> csvStreamFactory, char delimiter = ',')
    {
        ArgumentNullException.ThrowIfNull(csvStreamFactory);
        _csvStreamFactory = csvStreamFactory;
        _delimiter = delimiter;
    }

    /// <summary>
    /// Creates a <see cref="CsvLocalizer"/> that loads a CSV file from an Avalonia resource
    /// (<c>avares://</c> URI) via <see cref="AssetLoader.Open(Uri, Uri?)"/>.
    /// </summary>
    /// <param name="assetUri">The Avalonia resource URI.</param>
    /// <param name="delimiter">Field delimiter character. Defaults to <c>','</c>.</param>
    /// <returns>A new <see cref="CsvLocalizer"/> instance.</returns>
    public static CsvLocalizer FromAsset(Uri assetUri, char delimiter = ',')
    {
        ArgumentNullException.ThrowIfNull(assetUri);
        return new CsvLocalizer(() => AssetLoader.Open(assetUri), delimiter);
    }

    /// <inheritdoc />
    public override void Reload()
    {
        lock (_syncRoot)
        {
            using var reader = OpenReader();
            var content = reader.ReadToEnd();
            if (content.Length > 0 && content[0] == '\uFEFF')
                content = content[1..];

            var rows = ParseCsvRows(content, _delimiter);
            if (rows.Count == 0 || rows[0].Count == 0)
                throw new InvalidDataException("Language file is empty.");

            var headers = rows[0];
            if (headers.Count < 2)
                throw new InvalidDataException("Language file must declare at least one language column.");

            var languages = headers.Skip(1).Select(h => h.Trim()).ToList();
            var strings = new Dictionary<string, string[]>();

            for (var r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                if (row.Count == 0 || string.IsNullOrEmpty(row[0]))
                    continue;

                var entries = new string[row.Count - 1];
                for (var i = 0; i < entries.Length; i++)
                    entries[i] = NormalizeString(row[i + 1]);

                strings[row[0]] = entries;
            }

            _languages.Clear();
            _languages.AddRange(languages);
            _languageStrings = strings;

            ValidateLanguage();
            RebuildFallbackIndices();

            _hasLoaded = true;

            UpdateDisplayLanguages();
        }
    }

    /// <inheritdoc />
    protected override void OnLanguageChanged()
    {
        if (!_hasLoaded)
        {
            Reload();
            return;
        }

        ValidateLanguage();
        RebuildFallbackIndices();
        UpdateDisplayLanguages();
    }

    /// <inheritdoc />
    public override bool TryGet(string key, out string value)
    {
        EnsureLoaded();

        var strings = _languageStrings;
        if (strings.TryGetValue(key, out var langStrings))
        {
            var indices = _fallbackIndices;
            for (var i = 0; i < indices.Length; i++)
            {
                var index = indices[i];
                if (index >= 0 && index < langStrings.Length && !string.IsNullOrEmpty(langStrings[index]))
                {
                    value = langStrings[index];
                    return true;
                }
            }
        }

        value = "";
        return false;
    }

    /// <inheritdoc />
    public override string Get(string key)
    {
        return TryGet(key, out var value) ? value : HandleMissingKey(key);
    }

    private StreamReader OpenReader()
    {
        if (_csvStreamFactory != null)
            return new StreamReader(_csvStreamFactory(), Encoding.UTF8);

        var filePath = _csvFilePath!;
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"No language file '{filePath}'.", filePath);

        return new StreamReader(filePath, Encoding.UTF8);
    }

    private void RebuildFallbackIndices()
    {
        var indices = new List<int>();
        foreach (var candidate in GetFallbackChain(_language))
        {
            var index = FindExactLanguageIndex(candidate);
            if (index != -1 && !indices.Contains(index))
                indices.Add(index);
        }

        _fallbackIndices = indices.ToArray();
    }

    private static List<List<string>> ParseCsvRows(string content, char delimiter)
    {
        var rows = new List<List<string>>();
        if (content.Length == 0)
            return rows;

        var currentRow = new List<string>();
        var field = new StringBuilder();
        var i = 0;

        while (i < content.Length)
        {
            field.Clear();
            if (content[i] == '"')
            {
                i++; // skip opening quote
                var closed = false;
                while (i < content.Length)
                {
                    var ch = content[i++];
                    if (ch == '"')
                    {
                        if (i < content.Length && content[i] == '"')
                        {
                            field.Append('"');
                            i++;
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
                    throw new InvalidDataException("Unterminated quoted field in CSV language file.");

                currentRow.Add(field.ToString());

                // Skip trailing spaces before delimiter/newline if any.
                while (i < content.Length && content[i] != delimiter && content[i] != '\r' && content[i] != '\n')
                {
                    if (!char.IsWhiteSpace(content[i]))
                        throw new InvalidDataException($"Unexpected character '{content[i]}' after closing quote in CSV language file.");
                    i++;
                }
            }
            else
            {
                while (i < content.Length && content[i] != delimiter && content[i] != '\r' && content[i] != '\n')
                    field.Append(content[i++]);

                currentRow.Add(field.ToString());
            }

            if (i < content.Length && content[i] == delimiter)
            {
                i++;
                if (i == content.Length)
                    currentRow.Add("");
                continue;
            }

            if (i < content.Length && content[i] == '\r')
            {
                i++;
                if (i < content.Length && content[i] == '\n')
                    i++;
            }
            else if (i < content.Length && content[i] == '\n')
            {
                i++;
            }

            if (!IsBlankRow(currentRow))
                rows.Add(currentRow);
            currentRow = new List<string>();
        }

        if (currentRow.Count > 0 && !IsBlankRow(currentRow))
            rows.Add(currentRow);

        return rows;
    }

    private static bool IsBlankRow(List<string> row)
    {
        for (var i = 0; i < row.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(row[i]))
                return false;
        }

        return true;
    }
}
