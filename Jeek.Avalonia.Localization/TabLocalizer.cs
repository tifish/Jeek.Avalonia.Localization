using System.Text;
using Avalonia.Platform;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Loads localized strings from a tab-separated values (TSV) file or stream where the first row lists
/// language codes (starting from the second column) and subsequent rows contain key-value translations.
/// Supports per-key fallback across parent cultures and <see cref="BaseLocalizer.FallbackLanguage"/>.
/// </summary>
public class TabLocalizer : BaseLocalizer
{
    private readonly string? _tabFilePath;
    private readonly Func<Stream>? _tabStreamFactory;

    private IReadOnlyDictionary<string, string[]> _languageStrings =
        new Dictionary<string, string[]>();
    private int[] _fallbackIndices = [];

    /// <summary>
    /// Initializes a new instance that loads translations from the specified TSV file.
    /// </summary>
    /// <param name="tabFilePath">
    /// Path to the TSV file. Defaults to <c>Languages.tab</c> under <see cref="AppDomain.BaseDirectory"/>.
    /// </param>
    public TabLocalizer(string tabFilePath = "")
    {
        _tabFilePath =
            tabFilePath != ""
                ? tabFilePath
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Languages.tab");
    }

    /// <summary>
    /// Initializes a new instance that loads translations from a stream factory (for example, an embedded resource).
    /// </summary>
    /// <param name="tabStreamFactory">A factory that opens the UTF-8 encoded TSV stream.</param>
    public TabLocalizer(Func<Stream> tabStreamFactory)
    {
        ArgumentNullException.ThrowIfNull(tabStreamFactory);
        _tabStreamFactory = tabStreamFactory;
    }

    /// <summary>
    /// Creates a <see cref="TabLocalizer"/> that loads a TSV file from an Avalonia resource
    /// (<c>avares://</c> URI) via <see cref="AssetLoader.Open(Uri, Uri?)"/>.
    /// </summary>
    /// <param name="assetUri">The Avalonia resource URI.</param>
    /// <returns>A new <see cref="TabLocalizer"/> instance.</returns>
    public static TabLocalizer FromAsset(Uri assetUri)
    {
        ArgumentNullException.ThrowIfNull(assetUri);
        return new TabLocalizer(() => AssetLoader.Open(assetUri));
    }

    /// <inheritdoc />
    public override void Reload()
    {
        lock (_syncRoot)
        {
            using var reader = OpenReader();
            var headerLine = reader.ReadLine();
            if (string.IsNullOrEmpty(headerLine))
                throw new InvalidDataException("Language file is empty.");

            var headers = headerLine.Split('\t');
            var languages = headers.Skip(1).Select(h => h.Trim()).ToList();

            var strings = new Dictionary<string, string[]>();
            var line = reader.ReadLine();
            while (line != null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    var values = line.Split('\t');
                    if (values.Length > 0 && !string.IsNullOrEmpty(values[0]))
                    {
                        var entries = new string[values.Length - 1];
                        for (var i = 0; i < entries.Length; i++)
                            entries[i] = NormalizeString(values[i + 1]);

                        strings[values[0]] = entries;
                    }
                }

                line = reader.ReadLine();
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
        if (_tabStreamFactory != null)
            return new StreamReader(_tabStreamFactory(), Encoding.UTF8);

        var filePath = _tabFilePath!;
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
}
