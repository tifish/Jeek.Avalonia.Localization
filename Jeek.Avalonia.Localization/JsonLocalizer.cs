using System.Text.Json;
using Avalonia.Platform;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Loads localized strings from JSON files (one file per language) or from stream factories
/// such as embedded resources or Avalonia assets. Supports flat and nested JSON objects
/// (flattened with <c>.</c> separators, for example <c>Menu.File.Open</c>), AOT-safe parsing,
/// and per-key fallback.
/// </summary>
public class JsonLocalizer : BaseLocalizer
{
    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private const int MaxNestingDepth = 64;
    private readonly string? _languageJsonDirectory;
    private readonly Dictionary<string, Func<Stream>>? _languageStreams;

    private string? _loadedLanguage;
    private IReadOnlyDictionary<string, string>? _languageStrings;
    private IReadOnlyList<IReadOnlyDictionary<string, string>> _fallbackStrings = [];

    /// <summary>
    /// Initializes a new instance that loads <c>*.json</c> files from the specified directory.
    /// </summary>
    /// <param name="languageJsonDirectory">
    /// Directory containing language JSON files. Defaults to a <c>Languages</c> subfolder under <see cref="AppDomain.BaseDirectory"/>.
    /// </param>
    public JsonLocalizer(string languageJsonDirectory = "")
    {
        _languageJsonDirectory =
            languageJsonDirectory != ""
                ? languageJsonDirectory
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Languages");
    }

    /// <summary>
    /// Initializes a new instance that loads language JSON payloads from stream factories.
    /// Each factory may be invoked again when <see cref="Reload"/> or a language switch runs.
    /// </summary>
    /// <param name="languageStreams">A mapping of language codes to factories opening the corresponding JSON stream.</param>
    public JsonLocalizer(IReadOnlyDictionary<string, Func<Stream>> languageStreams)
    {
        ArgumentNullException.ThrowIfNull(languageStreams);
        _languageStreams = new Dictionary<string, Func<Stream>>(
            languageStreams,
            StringComparer.OrdinalIgnoreCase
        );
    }

    /// <summary>
    /// Creates a <see cref="JsonLocalizer"/> that loads language JSON files from Avalonia resources
    /// (<c>avares://</c> URIs) via <see cref="AssetLoader.Open(Uri, Uri?)"/>.
    /// </summary>
    /// <param name="languageAssets">A mapping of language codes to their Avalonia asset URIs.</param>
    /// <returns>A new <see cref="JsonLocalizer"/> instance.</returns>
    public static JsonLocalizer FromAssets(IReadOnlyDictionary<string, Uri> languageAssets)
    {
        ArgumentNullException.ThrowIfNull(languageAssets);
        var streams = new Dictionary<string, Func<Stream>>(
            languageAssets.Count,
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var (language, uri) in languageAssets)
        {
            ArgumentNullException.ThrowIfNull(uri);
            streams[language] = () => AssetLoader.Open(uri);
        }

        return new JsonLocalizer(streams);
    }

    /// <inheritdoc />
    public override void Reload()
    {
        lock (_syncRoot)
        {
            _loadedLanguage = null;
            _languageStrings = null;
            _fallbackStrings = [];
            _languages.Clear();

            if (_languageStreams != null)
            {
                foreach (var language in _languageStreams.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
                    _languages.Add(language);
            }
            else
            {
                var directory = _languageJsonDirectory!;
                if (!Directory.Exists(directory))
                    throw new DirectoryNotFoundException(directory);

                foreach (
                    var file in Directory
                        .GetFiles(directory, "*.json")
                        .OrderBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
                )
                {
                    _languages.Add(Path.GetFileNameWithoutExtension(file));
                }
            }

            ValidateLanguage();
            LoadStrings();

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

        var previousLoaded = _loadedLanguage;
        ValidateLanguage();
        if (string.Equals(previousLoaded, _language, StringComparison.OrdinalIgnoreCase))
            return;

        LoadStrings();
        UpdateDisplayLanguages();
    }

    /// <inheritdoc />
    public override bool TryGet(string key, out string value)
    {
        EnsureLoaded();

        var primary = _languageStrings;
        if (primary != null && primary.TryGetValue(key, out var langStr))
        {
            value = langStr;
            return true;
        }

        var fallbacks = _fallbackStrings;
        for (var i = 0; i < fallbacks.Count; i++)
        {
            if (fallbacks[i].TryGetValue(key, out var fallbackStr))
            {
                value = fallbackStr;
                return true;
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

    private void LoadStrings()
    {
        var primary = ReadLanguageDictionary(_language);
        var fallbacks = new List<IReadOnlyDictionary<string, string>>();

        foreach (var candidate in GetFallbackChain(_language))
        {
            if (string.Equals(candidate, _language, StringComparison.OrdinalIgnoreCase))
                continue;

            var index = FindExactLanguageIndex(candidate);
            if (index == -1)
                continue;

            fallbacks.Add(ReadLanguageDictionary(_languages[index]));
        }

        _languageStrings = primary;
        _fallbackStrings = fallbacks;
        _loadedLanguage = _language;
    }

    private Dictionary<string, string> ReadLanguageDictionary(string language)
    {
        string sourceName;
        Stream stream;

        if (_languageStreams != null)
        {
            if (!_languageStreams.TryGetValue(language, out var streamFactory))
                throw new FileNotFoundException($"No language stream for '{language}'.");

            sourceName = language;
            stream = streamFactory();
        }
        else
        {
            var languageFile = Path.Combine(_languageJsonDirectory!, language + ".json");
            if (!File.Exists(languageFile))
                throw new FileNotFoundException($"No language file '{languageFile}'.", languageFile);

            sourceName = languageFile;
            stream = File.OpenRead(languageFile);
        }

        using (stream)
        using (var document = JsonDocument.Parse(stream, JsonOptions))
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(
                    $"Language file '{sourceName}' does not contain a valid JSON object."
                );
            }

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            FlattenObject(document.RootElement, "", 0, sourceName, result);
            return result;
        }
    }

    private void FlattenObject(
        JsonElement obj,
        string prefix,
        int depth,
        string sourceName,
        Dictionary<string, string> result
    )
    {
        if (depth > MaxNestingDepth)
        {
            throw new InvalidDataException(
                $"Language file '{sourceName}' exceeds maximum JSON nesting depth ({MaxNestingDepth})."
            );
        }

        foreach (var property in obj.EnumerateObject())
        {
            var key = string.IsNullOrEmpty(prefix) ? property.Name : $"{prefix}.{property.Name}";
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    FlattenObject(property.Value, key, depth + 1, sourceName, result);
                    break;
                case JsonValueKind.String:
                    var value = property.Value.GetString() ?? "";
                    result[key] = NormalizeString(value);
                    break;
                case JsonValueKind.Null:
                    // Treat null values as absent so per-key fallback can resolve them.
                    break;
                default:
                    throw new InvalidDataException(
                        $"Language file '{sourceName}' contains an unsupported JSON value kind '{property.Value.ValueKind}' for key '{key}'."
                    );
            }
        }
    }
}
