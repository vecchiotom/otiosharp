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

    public bool IsReadOnly => false;

    public ICollection<string> Keys => KeyList();

    public ICollection<MediaReference> Values => KeyList().Select(key => this[key]).ToList();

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

    public void Add(string key, MediaReference value)
    {
        if (ContainsKey(key))
        {
            throw new ArgumentException("A media reference with this key already exists.", nameof(key));
        }

        this[key] = value;
    }

    public void Add(KeyValuePair<string, MediaReference> item) => Add(item.Key, item.Value);

    public void Clear()
    {
        foreach (var key in KeyList().Where(key => key != clip.ActiveMediaReferenceKey))
        {
            Remove(key);
        }
    }

    public bool Contains(KeyValuePair<string, MediaReference> item) =>
        TryGetValue(item.Key, out var value) && value.IsSameObject(item.Value);

    public bool ContainsKey(string key) => KeyList().Contains(key);

    public void CopyTo(KeyValuePair<string, MediaReference>[] array, int arrayIndex)
    {
        foreach (var pair in this)
        {
            array[arrayIndex++] = pair;
        }
    }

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

    public bool Remove(KeyValuePair<string, MediaReference> item) => Contains(item) && Remove(item.Key);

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
