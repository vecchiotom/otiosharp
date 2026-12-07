using System.Collections;

namespace OtioSharp;

/// <summary>A live list over a native child, effect or marker collection.</summary>
public sealed class OtioList<T> : IList<T>
    where T : OtioObject
{
    private readonly OtioObject owner;
    private readonly string key;

    internal OtioList(OtioObject owner, string key)
    {
        this.owner = owner;
        this.key = key;
    }

    public unsafe int Count
    {
        get
        {
            using var pin = owner.Pin();
            NativeError error = default;
            int count;
            error.ThrowIfFailed(NativeMethods.ListCount(pin.Handle, key, &count, &error));
            return count;
        }
    }

    public bool IsReadOnly => false;

    public unsafe T this[int index]
    {
        get
        {
            using var pin = owner.Pin();
            NativeError error = default;
            var native = NativeMethods.ListGet(pin.Handle, key, index, &error);
            return (T)OtioObject.Wrap(native, error);
        }

        set
        {
            RemoveAt(index);
            Insert(index, value);
        }
    }

    public void Add(T item) => Insert(Count, item);

    public unsafe void Insert(int index, T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        using var pin = owner.Pin();
        using var child = item.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.ListInsert(pin.Handle, key, index, child.Handle, &error));
    }

    public unsafe void RemoveAt(int index)
    {
        using var pin = owner.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.ListRemove(pin.Handle, key, index, &error));
    }

    public unsafe void Clear()
    {
        using var pin = owner.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.ListClear(pin.Handle, key, &error));
    }

    public int IndexOf(T item)
    {
        var count = Count;
        for (var i = 0; i < count; i++)
        {
            using var candidate = this[i];
            if (candidate.IsSameObject(item))
            {
                return i;
            }
        }

        return -1;
    }

    public bool Contains(T item) => IndexOf(item) >= 0;

    public bool Remove(T item)
    {
        var index = IndexOf(item);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    public void CopyTo(T[] array, int arrayIndex)
    {
        for (var i = 0; i < Count; i++)
        {
            array[arrayIndex + i] = this[i];
        }
    }

    public IEnumerator<T> GetEnumerator()
    {
        var count = Count;
        for (var i = 0; i < count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
