using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// Represents metadata for an available language.
/// </summary>
/// <param name="Code">The language code (for example, "en" or "zh-CN").</param>
/// <param name="NativeName">The language name in its own language (for example, "English" or "中文").</param>
/// <param name="DisplayName">The localized display name in the currently selected language.</param>
public sealed record LanguageInfo(string Code, string NativeName, string DisplayName);

/// <summary>
/// Provides data for the <see cref="BaseLocalizer.MissingKey"/> event.
/// </summary>
/// <param name="language">The active language code when the lookup occurred.</param>
/// <param name="key">The localization key that was not found.</param>
public sealed class MissingKeyEventArgs(string language, string key) : EventArgs
{
    /// <summary>
    /// Gets the active language code when the lookup occurred.
    /// </summary>
    public string Language { get; } = language;

    /// <summary>
    /// Gets the localization key that was not found.
    /// </summary>
    public string Key { get; } = key;

    /// <summary>
    /// Gets or sets an optional replacement value supplied by an event handler.
    /// </summary>
    public string? FallbackValue { get; set; }
}

/// <summary>
/// Specifies how a localizer behaves when a key cannot be found in either the active language or fallback languages.
/// </summary>
public enum MissingKeyBehavior
{
    /// <summary>
    /// Returns a formatted placeholder string in the form "{Language}:{Key}".
    /// </summary>
    ReturnFormattedKey = 0,

    /// <summary>
    /// Returns the raw key string.
    /// </summary>
    ReturnKey = 1,

    /// <summary>
    /// Throws a <see cref="KeyNotFoundException"/>.
    /// </summary>
    ThrowException = 2,
}

/// <summary>
/// Defines the contract for resolving localized strings and switching languages at runtime.
/// </summary>
public interface ILocalizer
{
    /// <summary>
    /// Reloads available languages and localized strings from the underlying source.
    /// </summary>
    void Reload();

    /// <summary>
    /// Gets the list of available language codes.
    /// </summary>
    List<string> Languages { get; }

    /// <summary>
    /// Gets the localized display names of available languages in the current language.
    /// </summary>
    ObservableCollection<string> DisplayLanguages { get; }

    /// <summary>
    /// Gets or sets the current language code (for example, "en" or "zh-CN").
    /// </summary>
    string Language { get; set; }

    /// <summary>
    /// Gets or sets the zero-based index of the current language in <see cref="Languages"/>.
    /// </summary>
    int LanguageIndex { get; set; }

    /// <summary>
    /// Gets or sets the fallback language code used when a language or key is not found.
    /// </summary>
    string FallbackLanguage { get; set; }

    /// <summary>
    /// Gets the <see cref="CultureInfo"/> corresponding to the current <see cref="Language"/>,
    /// or <see cref="CultureInfo.InvariantCulture"/> if the language code is not a valid culture name.
    /// </summary>
    CultureInfo CurrentCulture
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Language))
                return CultureInfo.InvariantCulture;

            try
            {
                return CultureInfo.GetCultureInfo(Language);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }
    }

    /// <summary>
    /// Gets the layout <see cref="global::Avalonia.Media.FlowDirection"/> corresponding to <see cref="CurrentCulture"/>.
    /// </summary>
    FlowDirection FlowDirection =>
        CurrentCulture.TextInfo.IsRightToLeft
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;

    /// <summary>
    /// Gets the localized string for the specified key.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <returns>The localized string, or a fallback placeholder if not found.</returns>
    string Get(string key);

    /// <summary>
    /// Attempts to get the localized string for the specified key without invoking missing-key placeholder formatting.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="value">When this method returns <see langword="true"/>, contains the localized string; otherwise, an empty string.</param>
    /// <returns><see langword="true"/> if the key was found; otherwise, <see langword="false"/>.</returns>
    bool TryGet(string key, out string value)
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

    /// <summary>
    /// Gets the localized string for the specified key and formats it with the provided arguments.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="args">The arguments used to format the localized string.</param>
    /// <returns>The formatted localized string, or the unformatted template if formatting fails.</returns>
    string Get(string key, params object?[] args)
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

    /// <summary>
    /// Resolves the format template of an interpolated string as a localization key and formats it with its arguments.
    /// If the key is not found, falls back to formatting the original interpolated template.
    /// </summary>
    /// <param name="text">The interpolated string whose <see cref="FormattableString.Format"/> is used as the lookup key.</param>
    /// <returns>The formatted localized string, or the formatted original template if not found or invalid.</returns>
    string Format(FormattableString text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var template = TryGet(text.Format, out var localized) ? localized : text.Format;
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

    /// <summary>
    /// Gets a pluralized localized string for the specified base key and count, resolving
    /// <c>{key}.Zero</c> (when <paramref name="count"/> is 0), <c>{key}.One</c> (when |<paramref name="count"/>| is 1),
    /// <c>{key}.Other</c>, and finally <paramref name="key"/>, then formats it with <paramref name="count"/>
    /// as <c>{0}</c> followed by any additional <paramref name="args"/>.
    /// </summary>
    /// <param name="key">The base localization key.</param>
    /// <param name="count">The item count used to select the plural form and passed as <c>{0}</c>.</param>
    /// <param name="args">Optional additional format arguments (<c>{1}</c>, <c>{2}</c>, ...).</param>
    /// <returns>The formatted localized string.</returns>
    string GetPlural(string key, long count, params object?[] args)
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

    /// <summary>
    /// Occurs when the active language changes.
    /// </summary>
    event EventHandler? LanguageChanged;
}
