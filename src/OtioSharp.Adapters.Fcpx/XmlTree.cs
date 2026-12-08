// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Fcpx;

internal sealed class MeteredAttributes : IEnumerable<KeyValuePair<string, string>>
{
    private readonly List<KeyValuePair<string, string>> items = [];

    internal int Count => items.Count;

    internal KeyValuePair<string, string> this[int index]
    {
        get => items[index];
        set
        {
            XElem.Meter?.Invoke(value.Value.Length);
            items[index] = value;
        }
    }

    internal void Add(KeyValuePair<string, string> attribute)
    {
        XElem.Meter?.Invoke(attribute.Key.Length + attribute.Value.Length + 4);
        items.Add(attribute);
    }

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => items.GetEnumerator();
}

internal sealed class XElem
{
    private string? text;

    [ThreadStatic]
    private static Action<long>? meter;

    internal XElem(string name, XElem? parent = null)
    {
        Meter?.Invoke((name.Length * 2) + 5);
        Name = name;
        Parent = parent;
    }

    internal static Action<long>? Meter
    {
        get => meter;
        set => meter = value;
    }

    internal string Name { get; }

    internal XElem? Parent { get; set; }

    internal MeteredAttributes Attributes { get; } = new();

    internal List<XElem> Children { get; } = [];

    internal string? Text
    {
        get => text;
        set
        {
            Meter?.Invoke(value?.Length ?? 0);
            text = value;
        }
    }

    internal string? Get(string name)
    {
        foreach (var attribute in Attributes)
        {
            if (attribute.Key == name)
            {
                return attribute.Value;
            }
        }

        return null;
    }

    internal void Set(string name, string value)
    {
        for (var index = 0; index < Attributes.Count; index++)
        {
            if (Attributes[index].Key == name)
            {
                Attributes[index] = new KeyValuePair<string, string>(name, value);
                return;
            }
        }

        Attributes.Add(new KeyValuePair<string, string>(name, value));
    }

    internal XElem Add(string name, params (string Key, string Value)[] attributes)
    {
        var child = new XElem(name, this);
        foreach (var (key, value) in attributes)
        {
            child.Attributes.Add(new KeyValuePair<string, string>(key, value));
        }

        Children.Add(child);
        return child;
    }

    internal void Append(XElem child)
    {
        child.Parent = this;
        Children.Add(child);
    }

    internal XElem? FindChild(string name)
    {
        foreach (var child in Children)
        {
            if (child.Name == name)
            {
                return child;
            }
        }

        return null;
    }

    internal IEnumerable<XElem> ChildrenNamed(string name)
    {
        foreach (var child in Children)
        {
            if (child.Name == name)
            {
                yield return child;
            }
        }
    }

    internal IEnumerable<XElem> Iter()
    {
        var pending = new Stack<XElem>();
        pending.Push(this);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            yield return element;
            for (var index = element.Children.Count - 1; index >= 0; index--)
            {
                pending.Push(element.Children[index]);
            }
        }
    }

    internal IEnumerable<XElem> Descendants(string name)
    {
        foreach (var element in Iter())
        {
            if (!ReferenceEquals(element, this) && element.Name == name)
            {
                yield return element;
            }
        }
    }

    internal string PathFromRoot()
    {
        var parts = new List<string>();
        var truncated = false;
        for (var element = this; element is not null; element = element.Parent)
        {
            if (parts.Count >= 32)
            {
                truncated = true;
                break;
            }

            parts.Add(element.Name.Length > 64 ? element.Name[..64] : element.Name);
        }

        parts.Reverse();
        return (truncated ? "/..." : string.Empty) + "/" + string.Join('/', parts);
    }
}
