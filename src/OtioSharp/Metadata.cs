using System.Collections;

namespace OtioSharp;

/// <summary>A live IDictionary view over a native any-dictionary (metadata or generator parameters).</summary>
public sealed class OtioDictionary : IDictionary<string, object?>
{
    private readonly OtioObject owner;
    private readonly string key;

    internal OtioDictionary(OtioObject owner, string key)
    {
        this.owner = owner;
        this.key = key;
    }

    /// <summary>The number of entries.</summary>
    public int Count => Load().Count;

    /// <summary>Always false.</summary>
    public bool IsReadOnly => false;

    /// <summary>The keys.</summary>
    public ICollection<string> Keys => Load().Keys;

    /// <summary>The values.</summary>
    public ICollection<object?> Values => Load().Values;

    /// <summary>The value for a key. Getting throws <see cref="KeyNotFoundException"/> for an unknown key. Every write reads the whole native dictionary, changes it and writes it back, so concurrent writers on one object can lose updates.</summary>
    public object? this[string name]
    {
        get => Load()[name];
        set => Mutate(dictionary => dictionary[name] = value);
    }

    /// <summary>Adds an entry.</summary>
    public void Add(string name, object? value) => Mutate(dictionary => dictionary.Add(name, value));

    /// <summary>Adds an entry.</summary>
    public void Add(KeyValuePair<string, object?> item) => Add(item.Key, item.Value);

    /// <summary>Removes every entry.</summary>
    public void Clear() => Mutate(dictionary => dictionary.Clear());

    /// <summary>Whether the dictionary holds the key with a value equal to the item's value, compared with <see cref="object.Equals(object, object)"/>.</summary>
    public bool Contains(KeyValuePair<string, object?> item) => Load().TryGetValue(item.Key, out var value) && Equals(value, item.Value);

    /// <summary>Whether the key exists.</summary>
    public bool ContainsKey(string name) => Load().ContainsKey(name);

    /// <summary>Copies the entries to an array.</summary>
    public void CopyTo(KeyValuePair<string, object?>[] array, int arrayIndex) =>
        ((ICollection<KeyValuePair<string, object?>>)Load()).CopyTo(array, arrayIndex);

    /// <summary>Removes an entry.</summary>
    public bool Remove(string name)
    {
        var removed = false;
        Mutate(dictionary => removed = dictionary.Remove(name));
        return removed;
    }

    /// <summary>Removes an entry.</summary>
    public bool Remove(KeyValuePair<string, object?> item) => Contains(item) && Remove(item.Key);

    /// <summary>Gets the value for a key if it exists.</summary>
    public bool TryGetValue(string name, out object? value) => Load().TryGetValue(name, out value);

    /// <summary>Enumerates the entries.</summary>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => Load().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private unsafe Dictionary<string, object?> Load()
    {
        using var pin = owner.Pin();
        NativeError error = default;
        var json = OtioObject.TakeString(NativeMethods.GetDictJson(pin.Handle, key, &error), error);
        return OtioJson.ParseDictionary(json);
    }

    private unsafe void Mutate(Action<Dictionary<string, object?>> change)
    {
        var dictionary = Load();
        change(dictionary);
        var json = OtioJson.Serialize(dictionary);
        using var pin = owner.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.SetDictJson(pin.Handle, key, json, &error));
    }
}
