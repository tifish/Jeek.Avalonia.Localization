namespace Jeek.Avalonia.Localization;

/// <summary>
/// A lightweight placeholder <see cref="ILocalizer"/> that returns <c>"Key: {key}"</c>.
/// Used as the default localizer before an application configures its own instance.
/// </summary>
public class TestLocalizer : BaseLocalizer
{
    /// <inheritdoc />
    protected override void OnLanguageChanged()
    {
        // Do nothing
    }

    /// <inheritdoc />
    public override void Reload()
    {
        _hasLoaded = true;
    }

    /// <inheritdoc />
    public override bool TryGet(string key, out string value)
    {
        value = $"Key: {key}";
        return true;
    }

    /// <inheritdoc />
    public override string Get(string key)
    {
        return $"Key: {key}";
    }
}
