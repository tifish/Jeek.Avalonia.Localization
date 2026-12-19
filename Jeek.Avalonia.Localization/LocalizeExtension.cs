using System.Globalization;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using Avalonia.Metadata;
using Avalonia.Threading;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// A XAML markup extension that binds a property to a localized string resolved through <see cref="Localizer"/>,
/// with optional static or data-bound format arguments, automatically updating when the active language
/// or any bound argument changes.
/// </summary>
public class LocalizeExtension : MarkupExtension
{
    private static readonly object UnsetArg = new();

    private static readonly IMultiValueConverter LocalizeKeyConverter =
        new LocalizeKeyMultiValueConverter();

    private static readonly LanguageChangedObservable SharedLanguageChanged = new();

    private object? _arg0 = UnsetArg;
    private object? _arg1 = UnsetArg;
    private object? _arg2 = UnsetArg;
    private object? _arg3 = UnsetArg;

    /// <summary>
    /// Initializes an empty instance for property-element XAML syntax.
    /// </summary>
    public LocalizeExtension() { }

    /// <summary>
    /// Initializes a new instance for a static localization key.
    /// </summary>
    /// <param name="key">The localization key.</param>
    public LocalizeExtension(string key)
    {
        Key = key;
    }

    /// <summary>
    /// Initializes a new instance for a dynamically bound localization key.
    /// </summary>
    /// <param name="keyBinding">A binding producing the localization key.</param>
    public LocalizeExtension(BindingBase keyBinding)
    {
        KeyBinding = keyBinding;
    }

    /// <summary>
    /// Initializes a new instance for a static localization key with one format argument.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="arg0">The first format argument (a static value or a binding).</param>
    public LocalizeExtension(string key, object? arg0)
    {
        Key = key;
        _arg0 = arg0;
    }

    /// <summary>
    /// Initializes a new instance for a static localization key with two format arguments.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="arg0">The first format argument (a static value or a binding).</param>
    /// <param name="arg1">The second format argument (a static value or a binding).</param>
    public LocalizeExtension(string key, object? arg0, object? arg1)
    {
        Key = key;
        _arg0 = arg0;
        _arg1 = arg1;
    }

    /// <summary>
    /// Initializes a new instance for a static localization key with three format arguments.
    /// </summary>
    /// <param name="key">The localization key.</param>
    /// <param name="arg0">The first format argument (a static value or a binding).</param>
    /// <param name="arg1">The second format argument (a static value or a binding).</param>
    /// <param name="arg2">The third format argument (a static value or a binding).</param>
    public LocalizeExtension(string key, object? arg0, object? arg1, object? arg2)
    {
        Key = key;
        _arg0 = arg0;
        _arg1 = arg1;
        _arg2 = arg2;
    }

    /// <summary>
    /// Initializes a new instance for a dynamically bound localization key with one format argument.
    /// </summary>
    /// <param name="keyBinding">A binding producing the localization key.</param>
    /// <param name="arg0">The first format argument (a static value or a binding).</param>
    public LocalizeExtension(BindingBase keyBinding, object? arg0)
    {
        KeyBinding = keyBinding;
        _arg0 = arg0;
    }

    /// <summary>
    /// Initializes a new instance for a dynamically bound localization key with two format arguments.
    /// </summary>
    /// <param name="keyBinding">A binding producing the localization key.</param>
    /// <param name="arg0">The first format argument (a static value or a binding).</param>
    /// <param name="arg1">The second format argument (a static value or a binding).</param>
    public LocalizeExtension(BindingBase keyBinding, object? arg0, object? arg1)
    {
        KeyBinding = keyBinding;
        _arg0 = arg0;
        _arg1 = arg1;
    }

    /// <summary>
    /// Gets or sets the static localization key.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>
    /// Gets or sets a binding producing the localization key dynamically.
    /// </summary>
    public BindingBase? KeyBinding { get; set; }

    /// <summary>
    /// Gets or sets the first format argument (static value or binding).
    /// </summary>
    public object? Arg0
    {
        get => ReferenceEquals(_arg0, UnsetArg) ? null : _arg0;
        set => _arg0 = value;
    }

    /// <summary>
    /// Gets or sets the second format argument (static value or binding).
    /// </summary>
    public object? Arg1
    {
        get => ReferenceEquals(_arg1, UnsetArg) ? null : _arg1;
        set => _arg1 = value;
    }

    /// <summary>
    /// Gets or sets the third format argument (static value or binding).
    /// </summary>
    public object? Arg2
    {
        get => ReferenceEquals(_arg2, UnsetArg) ? null : _arg2;
        set => _arg2 = value;
    }

    /// <summary>
    /// Gets or sets the fourth format argument (static value or binding).
    /// </summary>
    public object? Arg3
    {
        get => ReferenceEquals(_arg3, UnsetArg) ? null : _arg3;
        set => _arg3 = value;
    }

    /// <summary>
    /// Gets or sets an optional outer format string applied to the resolved localized text
    /// (for example, <c>"{}{0}:"</c> in XAML to append a colon without creating a separate key).
    /// </summary>
    public string? StringFormat { get; set; }

    /// <summary>
    /// Gets additional format arguments (static values or bindings) appended after <see cref="Arg0"/>–<see cref="Arg3"/>.
    /// Supports XAML content syntax for arbitrary argument counts.
    /// </summary>
    [Content]
    public IList<object?> Args { get; } = [];

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var collectedArgs = CollectArguments();

        if (KeyBinding == null && !HasBinding(collectedArgs))
        {
            return new LocalizedStringObservable(Key ?? "", collectedArgs, StringFormat).ToBinding();
        }

        if (KeyBinding != null && collectedArgs.Length == 0 && string.IsNullOrEmpty(StringFormat))
        {
            return new MultiBinding
            {
                Bindings = { KeyBinding, SharedLanguageChanged.ToBinding() },
                Mode = BindingMode.OneWay,
                Converter = LocalizeKeyConverter,
            };
        }

        var multiBinding = new MultiBinding { Mode = BindingMode.OneWay };
        multiBinding.Bindings.Add(SharedLanguageChanged.ToBinding());

        var keyBindingIndex = -1;
        if (KeyBinding != null)
        {
            keyBindingIndex = multiBinding.Bindings.Count;
            multiBinding.Bindings.Add(KeyBinding);
        }

        var staticSlots = new object?[collectedArgs.Length];
        var bindingIndices = new int[collectedArgs.Length];
        for (var i = 0; i < collectedArgs.Length; i++)
        {
            if (collectedArgs[i] is BindingBase binding)
            {
                bindingIndices[i] = multiBinding.Bindings.Count;
                multiBinding.Bindings.Add(binding);
            }
            else
            {
                bindingIndices[i] = -1;
                staticSlots[i] = collectedArgs[i];
            }
        }

        multiBinding.Converter = new LocalizeFormatMultiValueConverter(
            Key ?? "",
            keyBindingIndex,
            staticSlots,
            bindingIndices,
            StringFormat
        );
        return multiBinding;
    }

    private object?[] CollectArguments()
    {
        var positionalCount = 0;
        if (!ReferenceEquals(_arg3, UnsetArg))
            positionalCount = 4;
        else if (!ReferenceEquals(_arg2, UnsetArg))
            positionalCount = 3;
        else if (!ReferenceEquals(_arg1, UnsetArg))
            positionalCount = 2;
        else if (!ReferenceEquals(_arg0, UnsetArg))
            positionalCount = 1;

        var total = positionalCount + Args.Count;
        if (total == 0)
            return [];

        var result = new object?[total];
        if (positionalCount >= 1)
            result[0] = ReferenceEquals(_arg0, UnsetArg) ? null : _arg0;
        if (positionalCount >= 2)
            result[1] = ReferenceEquals(_arg1, UnsetArg) ? null : _arg1;
        if (positionalCount >= 3)
            result[2] = ReferenceEquals(_arg2, UnsetArg) ? null : _arg2;
        if (positionalCount >= 4)
            result[3] = ReferenceEquals(_arg3, UnsetArg) ? null : _arg3;

        for (var i = 0; i < Args.Count; i++)
            result[positionalCount + i] = Args[i];

        return result;
    }

    private static bool HasBinding(object?[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is BindingBase)
                return true;
        }

        return false;
    }

    private static bool TryUnwrapBindingValue(object? raw, out object? value)
    {
        if (raw is BindingNotification { HasValue: false })
        {
            value = null;
            return false;
        }

        if (raw is BindingNotification notification)
            raw = notification.Value;

        if (
            ReferenceEquals(raw, AvaloniaProperty.UnsetValue)
            || ReferenceEquals(raw, BindingOperations.DoNothing)
        )
        {
            value = null;
            return false;
        }

        value = raw;
        return true;
    }

    private static string ApplyStringFormat(string text, string? stringFormat)
    {
        if (string.IsNullOrEmpty(stringFormat))
            return text;

        try
        {
            return string.Format(Localizer.CurrentCulture, stringFormat, text);
        }
        catch (FormatException)
        {
            return text;
        }
    }

    private sealed class LocalizedStringObservable(
        string key,
        object?[]? args = null,
        string? stringFormat = null
    ) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            var disposed = false;
            var dispatcher = Dispatcher.UIThread;

            void Emit()
            {
                if (!Volatile.Read(ref disposed))
                {
                    var text =
                        args is { Length: > 0 } ? Localizer.Get(key, args) : Localizer.Get(key);
                    observer.OnNext(ApplyStringFormat(text, stringFormat));
                }
            }

            void OnLanguageChanged(object? sender, EventArgs e)
            {
                if (Volatile.Read(ref disposed))
                    return;

                if (dispatcher.CheckAccess())
                    Emit();
                else
                    dispatcher.Post(Emit);
            }

            Emit();
            Localizer.LanguageChanged += OnLanguageChanged;

            return new EventSubscription(() =>
            {
                Volatile.Write(ref disposed, true);
                Localizer.LanguageChanged -= OnLanguageChanged;
            });
        }
    }

    private sealed class LanguageChangedObservable : IObservable<int>
    {
        private int _version;

        public IDisposable Subscribe(IObserver<int> observer)
        {
            var disposed = false;
            var dispatcher = Dispatcher.UIThread;

            void Emit()
            {
                if (!Volatile.Read(ref disposed))
                    observer.OnNext(Interlocked.Increment(ref _version));
            }

            void OnLanguageChanged(object? sender, EventArgs e)
            {
                if (Volatile.Read(ref disposed))
                    return;

                if (dispatcher.CheckAccess())
                    Emit();
                else
                    dispatcher.Post(Emit);
            }

            Emit();
            Localizer.LanguageChanged += OnLanguageChanged;

            return new EventSubscription(() =>
            {
                Volatile.Write(ref disposed, true);
                Localizer.LanguageChanged -= OnLanguageChanged;
            });
        }
    }

    private sealed class LocalizeKeyMultiValueConverter : IMultiValueConverter
    {
        public object? Convert(
            IList<object?> values,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (values.Count == 0 || !TryUnwrapBindingValue(values[0], out var key))
                return BindingOperations.DoNothing;

            if (key is null)
                return "";

            var keyString = key as string ?? key.ToString();
            if (string.IsNullOrEmpty(keyString))
                return "";

            return Localizer.Get(keyString);
        }
    }

    private sealed class LocalizeFormatMultiValueConverter(
        string staticKey,
        int keyBindingIndex,
        object?[] staticSlots,
        int[] bindingIndices,
        string? stringFormat
    ) : IMultiValueConverter
    {
        public object? Convert(
            IList<object?> values,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            string keyString;
            if (keyBindingIndex >= 0)
            {
                if (
                    keyBindingIndex >= values.Count
                    || !TryUnwrapBindingValue(values[keyBindingIndex], out var rawKey)
                )
                {
                    return BindingOperations.DoNothing;
                }

                if (rawKey is null)
                    return "";

                keyString = rawKey as string ?? rawKey.ToString() ?? "";
                if (string.IsNullOrEmpty(keyString))
                    return "";
            }
            else
            {
                keyString = staticKey;
            }

            if (bindingIndices.Length == 0)
                return ApplyStringFormat(Localizer.Get(keyString), stringFormat);

            var args = new object?[bindingIndices.Length];
            for (var i = 0; i < bindingIndices.Length; i++)
            {
                var bindingIndex = bindingIndices[i];
                if (bindingIndex >= 0)
                {
                    if (
                        bindingIndex >= values.Count
                        || !TryUnwrapBindingValue(values[bindingIndex], out var argValue)
                    )
                    {
                        return BindingOperations.DoNothing;
                    }

                    args[i] = argValue;
                }
                else
                {
                    args[i] = staticSlots[i];
                }
            }

            return ApplyStringFormat(Localizer.Get(keyString, args), stringFormat);
        }
    }

    private sealed class EventSubscription(Action unsubscribe) : IDisposable
    {
        private Action? _unsubscribe = unsubscribe;

        public void Dispose()
        {
            Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
        }
    }
}
