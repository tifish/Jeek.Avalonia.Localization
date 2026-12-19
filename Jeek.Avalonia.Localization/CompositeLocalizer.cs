namespace Jeek.Avalonia.Localization;

/// <summary>
/// Combines multiple <see cref="ILocalizer"/> instances in priority order (first match wins),
/// enabling modular localization where an application can override or extend translations
/// provided by plugins or control libraries.
/// </summary>
public class CompositeLocalizer : BaseLocalizer
{
    private readonly ILocalizer[] _localizers;

    /// <summary>
    /// Initializes a new instance that queries the specified localizers in priority order.
    /// </summary>
    /// <param name="localizers">One or more child localizers ordered from highest to lowest priority.</param>
    public CompositeLocalizer(params ILocalizer[] localizers)
        : this((IEnumerable<ILocalizer>)localizers) { }

    /// <summary>
    /// Initializes a new instance that queries the specified localizers in priority order.
    /// </summary>
    /// <param name="localizers">One or more child localizers ordered from highest to lowest priority.</param>
    public CompositeLocalizer(IEnumerable<ILocalizer> localizers)
    {
        ArgumentNullException.ThrowIfNull(localizers);

        var list = new List<ILocalizer>();
        foreach (var localizer in localizers)
        {
            ArgumentNullException.ThrowIfNull(localizer);
            list.Add(localizer);
        }

        if (list.Count == 0)
            throw new ArgumentException("At least one localizer must be provided.", nameof(localizers));

        _localizers = list.ToArray();
    }

    /// <summary>
    /// Gets the child localizers ordered from highest to lowest priority.
    /// </summary>
    public IReadOnlyList<ILocalizer> Localizers => _localizers;

    /// <inheritdoc />
    public override void Reload()
    {
        lock (_syncRoot)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mergedLanguages = new List<string>();

            foreach (var child in _localizers)
            {
                child.FallbackLanguage = FallbackLanguage;
                TrySyncChildLanguage(child, _language);
                child.Reload();

                foreach (var lang in child.Languages)
                {
                    if (!string.IsNullOrWhiteSpace(lang) && seen.Add(lang))
                        mergedLanguages.Add(lang);
                }
            }

            _languages.Clear();
            _languages.AddRange(mergedLanguages);

            ValidateLanguage();
            SyncChildrenLanguage(_language);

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
        SyncChildrenLanguage(_language);
        UpdateDisplayLanguages();
    }

    /// <inheritdoc />
    protected override void OnFallbackLanguageChanged()
    {
        lock (_syncRoot)
        {
            foreach (var child in _localizers)
                child.FallbackLanguage = FallbackLanguage;
        }
    }

    /// <inheritdoc />
    public override bool TryGet(string key, out string value)
    {
        EnsureLoaded();

        for (var i = 0; i < _localizers.Length; i++)
        {
            if (_localizers[i].TryGet(key, out value))
                return true;
        }

        value = "";
        return false;
    }

    /// <inheritdoc />
    public override string Get(string key)
    {
        return TryGet(key, out var value) ? value : HandleMissingKey(key);
    }

    private void SyncChildrenLanguage(string language)
    {
        for (var i = 0; i < _localizers.Length; i++)
            TrySyncChildLanguage(_localizers[i], language);
    }

    private static void TrySyncChildLanguage(ILocalizer child, string language)
    {
        try
        {
            child.Language = language;
        }
        catch (KeyNotFoundException)
        {
            // A child source (such as an optional override/plugin pack) may not define every language.
        }
    }
}
