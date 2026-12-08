using System.Collections;

namespace OtioSharp;

/// <summary>A live dictionary view over the named media references of a clip.</summary>
public sealed class OtioMediaReferences : IDictionary<string, MediaReference>
{
    private readonly Clip clip;

    internal OtioMediaReferences(Clip clip)
    {
        this.clip = clip;
    }

    /// <summary>The number of entries.</summary>
    public unsafe int Count
    {
        get
        {
            using var pin = clip.Pin();
            NativeError error = default;
            int count;
            error.ThrowIfFailed(NativeMethods.MediaReferenceCount(pin.Handle, &count, &error));
            return count;
        }
    }

    /// <summary>Always false.</summary>
    public bool IsReadOnly => false;

    /// <summary>The keys.</summary>
    public ICollection<string> Keys => KeyList();

    /// <summary>The values.</summary>
    public ICollection<MediaReference> Values => KeyList().Select(key => this[key]).ToList();

    /// <summary>Gets or replaces the media reference stored under a key. Getting throws <see cref="ArgumentNullException"/> for a null key, and <see cref="KeyNotFoundException"/> when the native core returns no reference for the key, whatever the reason. Setting throws <see cref="ArgumentNullException"/> for a null key or value, and <see cref="OtioException"/> when the native core refuses.</summary>
    public unsafe MediaReference this[string key]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(key);
            using var pin = clip.Pin();
            NativeError error = default;
            var native = NativeMethods.MediaReferenceGet(pin.Handle, key, &error);
            if (native == IntPtr.Zero)
            {
                throw new KeyNotFoundException(key);
            }

            return (MediaReference)OtioObject.Wrap(native, error);
        }

        set
        {
            ArgumentNullException.ThrowIfNull(key);
            ArgumentNullException.ThrowIfNull(value);
            using var pin = clip.Pin();
            using var reference = value.Pin();
            NativeError error = default;
            error.ThrowIfFailed(NativeMethods.MediaReferenceSet(pin.Handle, key, reference.Handle, &error));
        }
    }

    /// <summary>Adds an entry.</summary>
    public void Add(string key, MediaReference value)
    {
        if (ContainsKey(key))
        {
            throw new ArgumentException("A media reference with this key already exists.", nameof(key));
        }

        this[key] = value;
    }

    /// <summary>Adds an entry.</summary>
    public void Add(KeyValuePair<string, MediaReference> item) => Add(item.Key, item.Value);

    /// <summary>Removes every entry except the one stored under the clip's <see cref="Clip.ActiveMediaReferenceKey"/>, which stays. The count after the call is therefore at least 1 when an active reference exists.</summary>
    public void Clear()
    {
        foreach (var key in KeyList().Where(key => key != clip.ActiveMediaReferenceKey))
        {
            Remove(key);
        }
    }

    /// <summary>Whether the key exists and its value is the same native object as the item's value (<see cref="OtioObject.IsSameObject(OtioObject?)"/>); equal but separate references do not match.</summary>
    public bool Contains(KeyValuePair<string, MediaReference> item) =>
        TryGetValue(item.Key, out var value) && value.IsSameObject(item.Value);

    /// <summary>Whether the key exists.</summary>
    public bool ContainsKey(string key) => KeyList().Contains(key);

    /// <summary>Copies the entries to an array.</summary>
    public void CopyTo(KeyValuePair<string, MediaReference>[] array, int arrayIndex)
    {
        foreach (var pair in this)
        {
            array[arrayIndex++] = pair;
        }
    }

    /// <summary>Removes an entry.</summary>
    public unsafe bool Remove(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!ContainsKey(key))
        {
            return false;
        }

        using var pin = clip.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.MediaReferenceRemove(pin.Handle, key, &error));
        return true;
    }

    /// <summary>Removes an entry.</summary>
    public bool Remove(KeyValuePair<string, MediaReference> item) => Contains(item) && Remove(item.Key);

    /// <summary>Gets the value for a key if it exists.</summary>
    public bool TryGetValue(string key, out MediaReference value)
    {
        if (!ContainsKey(key))
        {
            value = null!;
            return false;
        }

        value = this[key];
        return true;
    }

    /// <summary>Enumerates the entries.</summary>
    public IEnumerator<KeyValuePair<string, MediaReference>> GetEnumerator()
    {
        foreach (var key in KeyList())
        {
            yield return new KeyValuePair<string, MediaReference>(key, this[key]);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private unsafe List<string> KeyList()
    {
        var count = Count;
        var keys = new List<string>(count);
        using var pin = clip.Pin();
        for (var i = 0; i < count; i++)
        {
            NativeError error = default;
            keys.Add(OtioObject.TakeString(NativeMethods.MediaReferenceKey(pin.Handle, i, &error), error));
        }

        return keys;
    }
}
