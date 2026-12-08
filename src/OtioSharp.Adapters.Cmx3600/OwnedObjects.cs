namespace OtioSharp.Adapters.Cmx3600;

internal sealed class OwnedObjects : IDisposable
{
    private readonly List<OtioObject> items = [];

    [ThreadStatic]
    private static List<OtioObject>? probe;

    internal static List<OtioObject>? Probe
    {
        get => probe;
        set => probe = value;
    }

    internal T Add<T>(T item)
        where T : OtioObject
    {
        items.Add(item);
        probe?.Add(item);
        return item;
    }

    public void Dispose()
    {
        for (var index = items.Count - 1; index >= 0; index--)
        {
            items[index].Dispose();
        }

        items.Clear();
    }
}
