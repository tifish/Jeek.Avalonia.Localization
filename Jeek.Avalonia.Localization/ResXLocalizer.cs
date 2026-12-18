using System.Globalization;
using System.Resources;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Loads localized strings from a .NET <see cref="ResourceManager"/> (ResX) with runtime language switching.
/// </summary>
public class ResXLocalizer : BaseLocalizer
{
    private readonly ResourceManager _resourceManager;
    private readonly IReadOnlyList<string> _supportedLanguages;
    private readonly Action<CultureInfo>? _onCultureChanged;

    private CultureInfo _resourceCulture = CultureInfo.InvariantCulture;
    private CultureInfo[] _fallbackCultures = [];

    /// <summary>
    /// Initializes a new instance backed by the specified <see cref="ResourceManager"/>.
    /// </summary>
    /// <param name="resourceManager">The resource manager providing localized strings.</param>
    /// <param name="languages">The list of supported language codes (for example, <c>["en", "zh"]</c>).</param>
    /// <param name="onCultureChanged">
    /// Optional callback invoked when the active culture changes (for example, to update a generated <c>Resources.Culture</c> property).
    /// </param>
    public ResXLocalizer(
        ResourceManager resourceManager,
        IEnumerable<string> languages,
        Action<CultureInfo>? onCultureChanged = null
    )
    {
        ArgumentNullException.ThrowIfNull(resourceManager);
        ArgumentNullException.ThrowIfNull(languages);

        _resourceManager = resourceManager;
        _supportedLanguages = languages.ToList();
        _onCultureChanged = onCultureChanged;
    }

    /// <inheritdoc />
    public override void Reload()
    {
        lock (_syncRoot)
        {
            _languages.Clear();
            _languages.AddRange(_supportedLanguages);

            ValidateLanguage();
            UpdateCultures();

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
        UpdateCultures();
        UpdateDisplayLanguages();
    }

    /// <inheritdoc />
    public override bool TryGet(string key, out string value)
    {
        EnsureLoaded();

        var found = _resourceManager.GetString(key, _resourceCulture);
        if (found != null)
        {
            value = NormalizeString(found);
            return true;
        }

        var fallbacks = _fallbackCultures;
        for (var i = 0; i < fallbacks.Length; i++)
        {
            found = _resourceManager.GetString(key, fallbacks[i]);
            if (found != null)
            {
                value = NormalizeString(found);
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

    private void UpdateCultures()
    {
        var primary = ResolveCulture(_language);
        var fallbacks = new List<CultureInfo>();

        foreach (var candidate in GetFallbackChain(_language))
        {
            if (string.Equals(candidate, _language, StringComparison.OrdinalIgnoreCase))
                continue;

            var culture = ResolveCulture(candidate);
            if (!Equals(culture, primary) && !fallbacks.Contains(culture))
                fallbacks.Add(culture);
        }

        _resourceCulture = primary;
        _fallbackCultures = fallbacks.ToArray();
        _onCultureChanged?.Invoke(primary);
    }
}
