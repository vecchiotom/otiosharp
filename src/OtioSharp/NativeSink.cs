using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace OtioSharp;

internal sealed unsafe class NativeSink
{
    private const int Continue = 0;
    private const int Stop = 1;

    [ThreadStatic]
    private static bool receiving;

    private readonly Stream destination;
    private Exception? failure;

    private NativeSink(Stream destination)
    {
        this.destination = destination;
    }

    internal static void ThrowIfReceiving()
    {
        if (receiving)
        {
            throw new InvalidOperationException("An OtioSharp object cannot be used from the stream that WriteTo or WriteFile is writing to.");
        }
    }

    internal static void Write(OtioObject source, Stream destination, int indent)
    {
        var sink = new NativeSink(destination);
        var handle = GCHandle.Alloc(sink);
        try
        {
            NativeError error = default;
            int written;
            using (var pin = source.Pin())
            {
                written = NativeMethods.WriteStream(pin.Handle, indent, &Receive, GCHandle.ToIntPtr(handle), &error);
            }

            if (sink.failure is not null)
            {
                ExceptionDispatchInfo.Capture(sink.failure).Throw();
            }

            if (written == 0)
            {
                throw new OtioException(error.Code, error.GetMessage());
            }
        }
        finally
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Receive(IntPtr context, byte* data, long size)
    {
        var sink = (NativeSink)GCHandle.FromIntPtr(context).Target!;
        if (sink.failure is not null)
        {
            return Stop;
        }

        receiving = true;
        try
        {
            sink.destination.Write(new ReadOnlySpan<byte>(data, checked((int)size)));
            return Continue;
        }
        catch (Exception exception)
        {
            sink.failure = exception;
            return Stop;
        }
        finally
        {
            receiving = false;
        }
    }
}
