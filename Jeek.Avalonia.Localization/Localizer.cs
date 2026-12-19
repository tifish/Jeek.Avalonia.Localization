using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Provides static access to the active <see cref="ILocalizer"/> instance while preserving
/// <see cref="LanguageChanged"/> subscriptions across <see cref="SetLocalizer"/> calls.
/// </summary>
public static class Localizer
{
    private static readonly object _syncRoot = new();
    private static ILocalizer _localizer = new TestLocalizer();
    private static event EventHandler? _languageChanged;

    static Localizer()
    {
        _localizer.LanguageChanged += OnLocalizerLanguageChanged;
    }

    /// <summary>
    /// Gets the currently configured <see cref="ILocalizer"/> instance.
    /// </summary>
    public static ILocalizer Current => _localizer;

    /// <summary>
    /// Replaces the active <see cref="ILocalizer"/> instance while preserving existing
    /// <see cref="LanguageChanged"/> subscribers, then notifies them to refresh.
    /// </summary>
    /// <param name="localizer">The new localizer instance.</param>
    public static void SetLocalizer(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        lock (_syncRoot)
        {
            if (ReferenceEquals(_localizer, localizer))
                return;

            _localizer.LanguageChanged -= OnLocalizerLanguageChanged;
            _localizer = localizer;
            _localizer.LanguageChanged += OnLocalizerLanguageChanged;
        }

        _languageChanged?.Invoke(localizer, EventArgs.Empty);
    }

    /// <summary>
    /// Gets the list of available language codes.
    /// </summary>
    public static List<string> Languages => _localizer.Languages;

    /// <summary>
    /// Gets the localized display names of available languages in the current language.
    /// </summary>
    public static ObservableCollection<string> DisplayLanguages => _localizer.DisplayLanguages;

    /// <summary>
    /// Gets or sets the current language code.
    /// </summary>
    public static string Language
    {
        get => _localizer.Language;
        set => _localizer.Language = value;
    }

    /// <summary>
    /// Gets or sets the zero-based index of the current language in <see cref="Languages"/>.
    /// </summary>
    public static int LanguageIndex
    {
        get => _localizer.LanguageIndex;
        set => _localizer.LanguageIndex = value;
    }

    /// <summary>
    /// Gets or sets the fallback language code.
    /// </summary>
    public static string FallbackLanguage
    {
        get => _localizer.FallbackLanguage;
        set => _localizer.FallbackLanguage = value;
    }

    /// <summary>
    /// Gets the <see cref="CultureInfo"/> corresponding to the current <see cref="Language"/>.
    /// </summary>
    public static CultureInfo CurrentCulture => _localizer.CurrentCulture;

    /// <summary>
    /// Gets the layout <see cref="global::Avalonia.Media.FlowDirection"/> corresponding to <see cref="CurrentCulture"/>.
    /// </summary>
    public static FlowDirection FlowDirection => _localizer.FlowDirection;

    /// <summary>
    /// Reloads available languages and localized strings from the underlying source.
    /// </summary>
    public static void Reload()
    {
        _localizer.Reload();
    }

    /// <summary>
    /// Gets the localized string for the specified key.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <returns>The localized string.</returns>
    public static string Get(string key)
    {
        return _localizer.Get(key);
    }

    /// <summary>
    /// Attempts to get the localized string for the specified key.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="value">When this method returns <see langword="true"/>, contains the localized string; otherwise, an empty string.</param>
    /// <returns><see langword="true"/> if the key was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryGet(string key, out string value)
    {
        return _localizer.TryGet(key, out value);
    }

    /// <summary>
    /// Gets the localized string for the specified key and formats it with the provided arguments.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="args">The arguments used to format the localized string.</param>
    /// <returns>The formatted localized string, or the unformatted template if formatting fails.</returns>
    public static string Get(string key, params object?[] args)
    {
        return _localizer.Get(key, args);
    }

    /// <summary>
    /// Resolves the format template of an interpolated string as a localization key and formats it with its arguments.
    /// If the key is not found, falls back to formatting the original interpolated template.
    /// </summary>
    /// <param name="text">The interpolated string whose <see cref="FormattableString.Format"/> is used as the lookup key.</param>
    /// <returns>The formatted localized string.</returns>
    public static string Format(FormattableString text)
    {
        return _localizer.Format(text);
    }

    /// <summary>
    /// Gets a pluralized localized string for the specified base key and count, resolving
    /// <c>{key}.Zero</c>, <c>{key}.One</c>, <c>{key}.Other</c>, and finally <paramref name="key"/>,
    /// formatting with <paramref name="count"/> as <c>{0}</c> followed by any additional <paramref name="args"/>.
    /// </summary>
    /// <param name="key">The base localization key.</param>
    /// <param name="count">The item count used to select the plural form and passed as <c>{0}</c>.</param>
    /// <param name="args">Optional additional format arguments (<c>{1}</c>, <c>{2}</c>, ...).</param>
    /// <returns>The formatted localized string.</returns>
    public static string GetPlural(string key, long count, params object?[] args)
    {
        return _localizer.GetPlural(key, count, args);
    }

    /// <summary>
    /// Occurs when the active language changes or when a new localizer is installed via <see cref="SetLocalizer"/>.
    /// </summary>
    public static event EventHandler? LanguageChanged
    {
        add => _languageChanged += value;
        remove => _languageChanged -= value;
    }

    private static void OnLocalizerLanguageChanged(object? sender, EventArgs e)
    {
        _languageChanged?.Invoke(sender ?? _localizer, e);
    }
}
