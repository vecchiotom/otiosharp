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

    /// <summary>The number of entries.</summary>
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

    /// <summary>Always false.</summary>
    public bool IsReadOnly => false;

    /// <summary>Gets or replaces the child at an index. Setting removes the child at that index first and then inserts the new one, so if the insert fails the old child is already gone, and setting null removes the child and then throws <see cref="ArgumentNullException"/>. A bad index or a child the native core refuses raises <see cref="OtioException"/>.</summary>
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

    /// <summary>Adds an entry.</summary>
    public void Add(T item) => Insert(Count, item);

    /// <summary>Inserts an entry at an index.</summary>
    public unsafe void Insert(int index, T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        using var pin = owner.Pin();
        using var child = item.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.ListInsert(pin.Handle, key, index, child.Handle, &error));
    }

    /// <summary>Removes the entry at an index.</summary>
    public unsafe void RemoveAt(int index)
    {
        using var pin = owner.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.ListRemove(pin.Handle, key, index, &error));
    }

    /// <summary>Removes every entry.</summary>
    public unsafe void Clear()
    {
        using var pin = owner.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.ListClear(pin.Handle, key, &error));
    }

    /// <summary>The index of an entry, or -1.</summary>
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

    /// <summary>Whether the list holds the same native object as <paramref name="item"/> (<see cref="OtioObject.IsSameObject(OtioObject?)"/>); an equal but separate object does not match.</summary>
    public bool Contains(T item) => IndexOf(item) >= 0;

    /// <summary>Removes an entry.</summary>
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

    /// <summary>Copies the entries to an array.</summary>
    public void CopyTo(T[] array, int arrayIndex)
    {
        for (var i = 0; i < Count; i++)
        {
            array[arrayIndex + i] = this[i];
        }
    }

    /// <summary>Enumerates the entries.</summary>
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
