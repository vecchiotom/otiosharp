namespace OtioSharp;

internal sealed unsafe class NativeBuffer : IDisposable
{
    internal const int ChunkBytes = 64 * 1024;

    private IntPtr handle;

    internal NativeBuffer(IntPtr handle)
    {
        this.handle = handle;
    }

    internal long Length => NativeMethods.BufferSize(handle);

    internal void CopyTo(Stream destination)
    {
        var data = NativeMethods.BufferData(handle);
        var remaining = Length;
        while (remaining > 0)
        {
            var count = (int)Math.Min(ChunkBytes, remaining);
            destination.Write(new ReadOnlySpan<byte>(data, count));
            data += count;
            remaining -= count;
        }
    }

    public void Dispose()
    {
        var current = Interlocked.Exchange(ref handle, IntPtr.Zero);
        if (current != IntPtr.Zero)
        {
            NativeMethods.BufferFree(current);
        }
    }
}
