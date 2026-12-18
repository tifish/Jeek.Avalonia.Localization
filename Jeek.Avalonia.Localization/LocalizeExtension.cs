using System.Globalization;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// A XAML markup extension that binds a property to a localized string resolved through <see cref="Localizer"/>,
/// automatically updating when the active language changes.
/// </summary>
public class LocalizeExtension : MarkupExtension
{
    private static readonly IMultiValueConverter LocalizeKeyConverter =
        new LocalizeKeyMultiValueConverter();

    private static readonly LanguageChangedObservable SharedLanguageChanged = new();

    private readonly string? _key;
    private readonly BindingBase? _keyBinding;

    /// <summary>
    /// Initializes a new instance for a static localization key.
    /// </summary>
    /// <param name="key">The localization key.</param>
    public LocalizeExtension(string key)
    {
        _key = key;
    }

    /// <summary>
    /// Initializes a new instance for a dynamically bound localization key.
    /// </summary>
    /// <param name="keyBinding">A binding producing the localization key.</param>
    public LocalizeExtension(BindingBase keyBinding)
    {
        _keyBinding = keyBinding;
    }

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (_keyBinding != null)
        {
            return new MultiBinding
            {
                Bindings = { _keyBinding, SharedLanguageChanged.ToBinding() },
                Mode = BindingMode.OneWay,
                Converter = LocalizeKeyConverter,
            };
        }

        return new LocalizedStringObservable(_key ?? "").ToBinding();
    }

    private sealed class LocalizedStringObservable(string key) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            var disposed = false;

            void Emit()
            {
                if (!Volatile.Read(ref disposed))
                    observer.OnNext(Localizer.Get(key));
            }

            void OnLanguageChanged(object? sender, EventArgs e)
            {
                if (Volatile.Read(ref disposed))
                    return;

                if (Dispatcher.UIThread.CheckAccess())
                    Emit();
                else
                    Dispatcher.UIThread.Post(Emit);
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

            void Emit()
            {
                if (!Volatile.Read(ref disposed))
                    observer.OnNext(Interlocked.Increment(ref _version));
            }

            void OnLanguageChanged(object? sender, EventArgs e)
            {
                if (Volatile.Read(ref disposed))
                    return;

                if (Dispatcher.UIThread.CheckAccess())
                    Emit();
                else
                    Dispatcher.UIThread.Post(Emit);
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
            if (values.Count == 0)
                return BindingOperations.DoNothing;

            var key = values[0];
            if (key is BindingNotification { HasValue: false })
                return BindingOperations.DoNothing;

            if (key is BindingNotification bindingNotification)
                key = bindingNotification.Value;

            if (
                ReferenceEquals(key, AvaloniaProperty.UnsetValue)
                || ReferenceEquals(key, BindingOperations.DoNothing)
            )
            {
                return BindingOperations.DoNothing;
            }

            if (key is null)
                return "";

            var keyString = key as string ?? key.ToString();
            if (string.IsNullOrEmpty(keyString))
                return "";

            return Localizer.Get(keyString);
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
