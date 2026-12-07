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

    public int Count => Load().Count;

    public bool IsReadOnly => false;

    public ICollection<string> Keys => Load().Keys;

    public ICollection<object?> Values => Load().Values;

    public object? this[string name]
    {
        get => Load()[name];
        set => Mutate(dictionary => dictionary[name] = value);
    }

    public void Add(string name, object? value) => Mutate(dictionary => dictionary.Add(name, value));

    public void Add(KeyValuePair<string, object?> item) => Add(item.Key, item.Value);

    public void Clear() => Mutate(dictionary => dictionary.Clear());

    public bool Contains(KeyValuePair<string, object?> item) => Load().TryGetValue(item.Key, out var value) && Equals(value, item.Value);

    public bool ContainsKey(string name) => Load().ContainsKey(name);

    public void CopyTo(KeyValuePair<string, object?>[] array, int arrayIndex) =>
        ((ICollection<KeyValuePair<string, object?>>)Load()).CopyTo(array, arrayIndex);

    public bool Remove(string name)
    {
        var removed = false;
        Mutate(dictionary => removed = dictionary.Remove(name));
        return removed;
    }

    public bool Remove(KeyValuePair<string, object?> item) => Contains(item) && Remove(item.Key);

    public bool TryGetValue(string name, out object? value) => Load().TryGetValue(name, out value);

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
