namespace OtioSharp.Adapters.Cmx3600;

internal sealed class OwnedObjects : IDisposable
{
    private readonly List<OtioObject> items = [];

    internal T Add<T>(T item)
        where T : OtioObject
    {
        items.Add(item);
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
