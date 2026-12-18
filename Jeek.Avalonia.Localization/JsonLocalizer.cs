using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jeek.Avalonia.Localization;

[JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class LocalizationJsonContext : JsonSerializerContext;

/// <summary>
/// Loads localized strings from JSON files (one file per language) or from stream factories
/// such as embedded resources. Supports AOT-safe source-generated deserialization and per-key fallback.
/// </summary>
public class JsonLocalizer : BaseLocalizer
{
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
        Dictionary<string, string>? raw;
        string sourceName;

        if (_languageStreams != null)
        {
            if (!_languageStreams.TryGetValue(language, out var streamFactory))
                throw new FileNotFoundException($"No language stream for '{language}'.");

            sourceName = language;
            using var stream = streamFactory();
            raw = JsonSerializer.Deserialize(
                stream,
                LocalizationJsonContext.Default.DictionaryStringString
            );
        }
        else
        {
            var languageFile = Path.Combine(_languageJsonDirectory!, language + ".json");
            if (!File.Exists(languageFile))
                throw new FileNotFoundException($"No language file '{languageFile}'.", languageFile);

            sourceName = languageFile;
            using var stream = File.OpenRead(languageFile);
            raw = JsonSerializer.Deserialize(
                stream,
                LocalizationJsonContext.Default.DictionaryStringString
            );
        }

        if (raw == null)
            throw new InvalidDataException($"Language file '{sourceName}' does not contain a valid JSON object.");

        if (!UnescapeNewLines)
            return raw;

        var normalized = new Dictionary<string, string>(raw.Count, raw.Comparer);
        foreach (var (k, v) in raw)
            normalized[k] = NormalizeString(v);

        return normalized;
    }
}
