using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Jeek.Avalonia.Localization;

#pragma warning disable CS0618
internal class FastObservableCollection<T> : ObservableCollection<T>, IFastObservableCollection
#pragma warning restore CS0618
{
    private bool _suppressChangedEvent;

    public void Replace(IEnumerable<T> other)
    {
        _suppressChangedEvent = true;
        try
        {
            Clear();
            foreach (var item in other)
                Add(item);
        }
        finally
        {
            _suppressChangedEvent = false;
        }

        NotifyReset();
    }

    public void Replace(IEnumerable other)
    {
        _suppressChangedEvent = true;
        try
        {
            Clear();
            foreach (T item in other)
                Add(item);
        }
        finally
        {
            _suppressChangedEvent = false;
        }

        NotifyReset();
    }

    /// <summary>
    /// Updates items in place when the collection size is unchanged to avoid resetting selector controls;
    /// otherwise replaces the entire collection with a single reset notification.
    /// </summary>
    public void ReplaceInPlace(IReadOnlyList<T> other, IEqualityComparer<T>? comparer = null)
    {
        comparer ??= EqualityComparer<T>.Default;
        if (Count != other.Count)
        {
            Replace(other);
            return;
        }

        for (var i = 0; i < other.Count; i++)
        {
            if (!comparer.Equals(this[i], other[i]))
                this[i] = other[i];
        }
    }

    private void NotifyReset()
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)
        );
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (_suppressChangedEvent)
            return;

        base.OnPropertyChanged(e);
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (_suppressChangedEvent)
            return;

        base.OnCollectionChanged(e);
    }
}

/// <summary>
/// Internal collection replacement helper.
/// </summary>
[Obsolete("Internal helper; will be removed in a future major version.")]
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IFastObservableCollection
{
    /// <summary>
    /// Replaces all items in the collection.
    /// </summary>
    /// <param name="other">The replacement items.</param>
    void Replace(IEnumerable other);
}
