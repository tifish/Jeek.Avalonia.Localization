using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Provides a thread-safe base implementation of <see cref="ILocalizer"/> with culture fallback,
/// lazy loading, missing-key handling, and <see cref="INotifyPropertyChanged"/> support.
/// </summary>
public abstract class BaseLocalizer : ILocalizer, INotifyPropertyChanged
{
    /// <summary>
    /// Synchronization object protecting lazy initialization and reload operations.
    /// </summary>
    protected readonly object _syncRoot = new();

    private string _fallbackLanguage = "en";

    /// <summary>
    /// Gets or sets the fallback language when the current language or a key is not found.
    /// </summary>
    public string FallbackLanguage
    {
        get => _fallbackLanguage;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || _fallbackLanguage == value)
                return;

            _fallbackLanguage = value;
            OnFallbackLanguageChanged();
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets how missing keys are handled after all fallback languages have been checked.
    /// </summary>
    public MissingKeyBehavior MissingKeyBehavior { get; set; } =
        MissingKeyBehavior.ReturnFormattedKey;

    /// <summary>
    /// Gets or sets a value indicating whether literal <c>\n</c> sequences are converted to newline characters when loading strings.
    /// Defaults to <see langword="true"/> for backwards compatibility.
    /// </summary>
    public bool UnescapeNewLines { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether changing <see cref="Language"/> also updates
    /// <see cref="CultureInfo.CurrentUICulture"/> and <see cref="CultureInfo.DefaultThreadCurrentUICulture"/>.
    /// Defaults to <see langword="false"/>.
    /// </summary>
    public bool SyncCurrentUICulture { get; set; }

    /// <summary>
    /// Backing list of available language codes.
    /// </summary>
    protected readonly List<string> _languages = [];

    /// <summary>
    /// Gets the list of available languages (for example, ["en", "zh"]).
    /// </summary>
    public List<string> Languages
    {
        get
        {
            EnsureLoaded();
            return _languages;
        }
    }

    private readonly FastObservableCollection<string> _displayLanguages = new();

    /// <summary>
    /// Gets the display names of available languages in the current language (for example, ["English", "Chinese"]).
    /// </summary>
    public ObservableCollection<string> DisplayLanguages
    {
        get
        {
            EnsureLoaded();
            return _displayLanguages;
        }
    }

    private readonly FastObservableCollection<LanguageInfo> _availableLanguages = new();

    /// <summary>
    /// Gets metadata for available languages, including each language's code, native name, and localized display name.
    /// </summary>
    public ObservableCollection<LanguageInfo> AvailableLanguages
    {
        get
        {
            EnsureLoaded();
            return _availableLanguages;
        }
    }

    /// <summary>
    /// Backing field for <see cref="Language"/>.
    /// </summary>
    protected string _language = GetInitialLanguage();

    /// <summary>
    /// Gets or sets the current language code (for example, "en" or "zh-CN").
    /// </summary>
    public string Language
    {
        get => _language;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            var previousLanguage = _language;
            var previousIndex = _languageIndex;

            if (string.Equals(previousLanguage, value, StringComparison.OrdinalIgnoreCase))
                return;

            lock (_syncRoot)
            {
                previousLanguage = _language;
                previousIndex = _languageIndex;

                if (string.Equals(previousLanguage, value, StringComparison.OrdinalIgnoreCase))
                    return;

                _language = value;
                if (_hasLoaded)
                {
                    OnLanguageChanged();

                    if (_languages.Count > 0)
                    {
                        var matchedIndex = FindExactLanguageIndex(_language);
                        if (matchedIndex != -1)
                            _languageIndex = matchedIndex;
                    }
                }
            }

            if (
                !string.Equals(previousLanguage, _language, StringComparison.OrdinalIgnoreCase)
                || previousIndex != _languageIndex
            )
            {
                NotifyLanguageStateChanged();
            }
        }
    }

    private int _languageIndex = -1;

    /// <summary>
    /// Gets or sets the zero-based index of the current language in <see cref="Languages"/>.
    /// </summary>
    public int LanguageIndex
    {
        get
        {
            EnsureLoaded();
            return _languageIndex;
        }
        set
        {
            var languages = Languages;
            if (value < 0 || value >= languages.Count)
                return;

            if (_languageIndex == value)
                return;

            Language = languages[value];
        }
    }

    /// <summary>
    /// Gets the <see cref="CultureInfo"/> corresponding to the current <see cref="Language"/>.
    /// </summary>
    public CultureInfo CurrentCulture => ResolveCulture(_language);

    /// <summary>
    /// Gets the layout <see cref="global::Avalonia.Media.FlowDirection"/> corresponding to <see cref="CurrentCulture"/>.
    /// </summary>
    public FlowDirection FlowDirection =>
        CurrentCulture.TextInfo.IsRightToLeft
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;

    /// <summary>
    /// Called when <see cref="FallbackLanguage"/> changes.
    /// </summary>
    protected virtual void OnFallbackLanguageChanged() { }

    /// <summary>
    /// Resolves <see cref="_language"/> against <see cref="_languages"/> using exact, parent-culture,
    /// and fallback-language matching, updating the backing fields directly without re-entering property setters.
    /// </summary>
    /// <exception cref="KeyNotFoundException">
    /// Thrown when neither the requested language nor <see cref="FallbackLanguage"/> matches any available language.
    /// </exception>
    protected void ValidateLanguage()
    {
        var languageIndex = ResolveLanguageIndex(_language);
        if (languageIndex == -1)
            throw new KeyNotFoundException(_language);

        _languageIndex = languageIndex;
        _language = _languages[languageIndex];
    }

    /// <summary>
    /// Resolves the best matching index in <see cref="_languages"/> for the specified language using
    /// case-insensitive exact match, parent culture hierarchy, and <see cref="FallbackLanguage"/>.
    /// </summary>
    /// <param name="language">The requested language code.</param>
    /// <returns>The matching index, or -1 if no match exists.</returns>
    protected int ResolveLanguageIndex(string language)
    {
        foreach (var candidate in GetFallbackChain(language))
        {
            var index = FindExactLanguageIndex(candidate);
            if (index != -1)
                return index;
        }

        return -1;
    }

    /// <summary>
    /// Returns the ordered, deduplicated fallback chain of language codes starting from the specified language
    /// (defaults to the current <see cref="Language"/>).
    /// </summary>
    /// <param name="language">The starting language code, or <see langword="null"/> to use the current language.</param>
    /// <returns>An ordered sequence of candidate language codes.</returns>
    protected IEnumerable<string> GetFallbackChain(string? language = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var code in EnumerateCultureAndParents(language ?? _language))
        {
            if (seen.Add(code))
                yield return code;
        }

        if (!string.IsNullOrWhiteSpace(_fallbackLanguage))
        {
            foreach (var code in EnumerateCultureAndParents(_fallbackLanguage))
            {
                if (seen.Add(code))
                    yield return code;
            }
        }
    }

    /// <summary>
    /// Finds the index of the specified language code in <see cref="_languages"/> using case-insensitive comparison.
    /// </summary>
    /// <param name="language">The language code to find.</param>
    /// <returns>The matching index, or -1 if not found.</returns>
    protected int FindExactLanguageIndex(string language)
    {
        for (var i = 0; i < _languages.Count; i++)
        {
            if (string.Equals(_languages[i], language, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Updates <see cref="DisplayLanguages"/> and <see cref="AvailableLanguages"/> after languages or translations change.
    /// </summary>
    protected void UpdateDisplayLanguages()
    {
        var displayLanguages = new List<string>(_languages.Count);
        var availableLanguages = new List<LanguageInfo>(_languages.Count);

        foreach (var code in _languages)
        {
            var displayName = TryGet(code, out var translated) ? translated : code;
            var nativeName = GetNativeName(code, displayName);
            displayLanguages.Add(displayName);
            availableLanguages.Add(new LanguageInfo(code, nativeName, displayName));
        }

        _displayLanguages.ReplaceInPlace(displayLanguages, StringComparer.Ordinal);
        _availableLanguages.ReplaceInPlace(availableLanguages);
    }

    /// <summary>
    /// Applies configured newline unescaping to a loaded string value.
    /// </summary>
    /// <param name="value">The raw loaded string.</param>
    /// <returns>The normalized string.</returns>
    protected string NormalizeString(string value)
    {
        return UnescapeNewLines ? value.Replace("\\n", "\n") : value;
    }

    /// <summary>
    /// Handles a key lookup miss by raising <see cref="MissingKey"/> and applying <see cref="MissingKeyBehavior"/>.
    /// </summary>
    /// <param name="key">The missing localization key.</param>
    /// <returns>The resolved fallback value.</returns>
    protected string HandleMissingKey(string key)
    {
        var handler = MissingKey;
        if (handler != null)
        {
            var args = new MissingKeyEventArgs(_language, key);
            handler(this, args);
            if (args.FallbackValue != null)
                return args.FallbackValue;
        }

        return MissingKeyBehavior switch
        {
            MissingKeyBehavior.ReturnKey => key,
            MissingKeyBehavior.ThrowException => throw new KeyNotFoundException(
                $"Localization key '{key}' was not found for language '{_language}'."
            ),
            _ => $"{Language}:{key}",
        };
    }

    /// <summary>
    /// Ensures <see cref="Reload"/> has been called at least once in a thread-safe manner.
    /// </summary>
    protected void EnsureLoaded()
    {
        if (_hasLoaded)
            return;

        lock (_syncRoot)
        {
            if (!_hasLoaded)
                Reload();
        }
    }

    /// <summary>
    /// Called when <see cref="Language"/> is changed so implementations can load the corresponding strings.
    /// </summary>
    protected abstract void OnLanguageChanged();

    /// <summary>
    /// Indicates whether <see cref="Reload"/> has completed at least once.
    /// </summary>
    protected volatile bool _hasLoaded;

    /// <inheritdoc />
    public abstract void Reload();

    /// <inheritdoc />
    public abstract string Get(string key);

    /// <inheritdoc />
    public virtual bool TryGet(string key, out string value)
    {
        var result = Get(key);
        if (result == $"{Language}:{key}")
        {
            value = "";
            return false;
        }

        value = result;
        return true;
    }

    /// <inheritdoc />
    public string Get(string key, params object?[] args)
    {
        var template = Get(key);
        if (args.Length == 0)
            return template;

        try
        {
            return string.Format(CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <inheritdoc />
    public virtual string Format(FormattableString text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string template;
        if (TryGet(text.Format, out var localized))
        {
            template = localized;
        }
        else
        {
            var handler = MissingKey;
            if (handler != null)
            {
                var eventArgs = new MissingKeyEventArgs(_language, text.Format);
                handler(this, eventArgs);
                template = eventArgs.FallbackValue ?? text.Format;
            }
            else
            {
                template = text.Format;
            }
        }

        var args = text.GetArguments();
        if (args.Length == 0)
            return template;

        var culture = CurrentCulture;
        try
        {
            return string.Format(culture, template, args);
        }
        catch (FormatException)
        {
            if (!string.Equals(template, text.Format, StringComparison.Ordinal))
            {
                try
                {
                    return string.Format(culture, text.Format, args);
                }
                catch (FormatException)
                {
                    return template;
                }
            }

            return template;
        }
    }

    /// <inheritdoc />
    public virtual string GetPlural(string key, long count, params object?[] args)
    {
        string template;
        if (count == 0 && TryGet($"{key}.Zero", out var zero))
            template = zero;
        else if ((count == 1 || count == -1) && TryGet($"{key}.One", out var one))
            template = one;
        else if (TryGet($"{key}.Other", out var other))
            template = other;
        else
            template = Get(key);

        object?[] formatArgs;
        if (args.Length == 0)
        {
            formatArgs = [count];
        }
        else
        {
            formatArgs = new object?[args.Length + 1];
            formatArgs[0] = count;
            Array.Copy(args, 0, formatArgs, 1, args.Length);
        }

        try
        {
            return string.Format(CurrentCulture, template, formatArgs);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <inheritdoc />
    public event EventHandler? LanguageChanged;

    /// <summary>
    /// Occurs when a key cannot be found in either the active language or fallback languages.
    /// </summary>
    public event EventHandler<MissingKeyEventArgs>? MissingKey;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Raises <see cref="LanguageChanged"/> with this localizer instance as the sender.
    /// </summary>
    public void FireLanguageChanged()
    {
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Raises <see cref="PropertyChanged"/> for the specified property.
    /// </summary>
    /// <param name="propertyName">The name of the property that changed.</param>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void NotifyLanguageStateChanged()
    {
        var culture = CurrentCulture;
        if (SyncCurrentUICulture && !Equals(culture, CultureInfo.InvariantCulture))
        {
            CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
        }

        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(LanguageIndex));
        OnPropertyChanged(nameof(CurrentCulture));
        OnPropertyChanged(nameof(FlowDirection));
        FireLanguageChanged();
    }

    private static string GetInitialLanguage()
    {
        var uiCulture = CultureInfo.CurrentUICulture;
        if (!string.IsNullOrEmpty(uiCulture.Name))
            return uiCulture.Name;

        var culture = CultureInfo.CurrentCulture;
        return !string.IsNullOrEmpty(culture.Name) ? culture.Name : "en";
    }

    /// <summary>
    /// Resolves a <see cref="CultureInfo"/> from a language code, returning <see cref="CultureInfo.InvariantCulture"/> if invalid.
    /// </summary>
    protected static CultureInfo ResolveCulture(string language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return CultureInfo.InvariantCulture;

        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static IEnumerable<string> EnumerateCultureAndParents(string language)
    {
        if (string.IsNullOrWhiteSpace(language))
            yield break;

        yield return language;

        var culture = ResolveCulture(language);
        if (!Equals(culture, CultureInfo.InvariantCulture))
        {
            var parent = culture.Parent;
            while (!string.IsNullOrEmpty(parent.Name))
            {
                yield return parent.Name;
                parent = parent.Parent;
            }
        }

        // Also walk hyphen-separated segments for custom codes not recognized by CultureInfo.
        var current = language;
        var dashIndex = current.LastIndexOf('-');
        while (dashIndex > 0)
        {
            current = current[..dashIndex];
            yield return current;
            dashIndex = current.LastIndexOf('-');
        }
    }

    private static string GetNativeName(string code, string fallback)
    {
        var culture = ResolveCulture(code);
        if (
            !Equals(culture, CultureInfo.InvariantCulture)
            && !string.IsNullOrWhiteSpace(culture.NativeName)
        )
        {
            return culture.NativeName;
        }

        return !string.IsNullOrWhiteSpace(fallback) ? fallback : code;
    }
}
