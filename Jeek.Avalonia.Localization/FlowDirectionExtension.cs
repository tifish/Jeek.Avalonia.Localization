using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;

namespace Jeek.Avalonia.Localization;

/// <summary>
/// A XAML markup extension that binds a <see cref="FlowDirection"/> property (for example on a Window)
/// to <see cref="Localizer.FlowDirection"/>, automatically updating when the active language changes.
/// </summary>
public class FlowDirectionExtension : MarkupExtension
{
    private static readonly FlowDirectionObservable SharedFlowDirection = new();

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        SharedFlowDirection.ToBinding();

    private sealed class FlowDirectionObservable : IObservable<FlowDirection>
    {
        public IDisposable Subscribe(IObserver<FlowDirection> observer)
        {
            var disposed = false;
            var dispatcher = Dispatcher.UIThread;

            void Emit()
            {
                if (!Volatile.Read(ref disposed))
                    observer.OnNext(Localizer.FlowDirection);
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

    private sealed class EventSubscription(Action unsubscribe) : IDisposable
    {
        private Action? _unsubscribe = unsubscribe;

        public void Dispose()
        {
            Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
        }
    }
}
