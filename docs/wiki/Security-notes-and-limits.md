# Security notes and limits

## Untrusted `.otio` input

`OtioObject.ReadFile`, `ReadString` and `ReadStream` read the content once, check its size and nesting depth against `OtioReadOptions`, and parse that same content. The defaults are 256 nesting levels and 64 MiB. Change them by passing your own `OtioReadOptions` to a call (`OtioReadOptions.Default` is immutable; use `OtioReadOptions.Default with { MaxDepth = 64 }` to derive one); `MaxDepth` accepts 1 to 1024 and `MaxBytes` accepts 1 to `Int32.MaxValue`.

```csharp readme:read-limits
var limits = new OtioReadOptions { MaxDepth = 64, MaxBytes = 16 };
try
{
    using var untrusted = OtioObject.ReadFile("simple_cut.otio", limits);
}
catch (OtioException error) when (error.Code == OtioReadOptions.DocumentTooLargeCode)
{
    Console.WriteLine($"refused: code {error.Code}");
}
```

- The native parser has its own guard and refuses text nested deeper than 1024 levels.
- Objects built through the API are checked for cycles on insert. A very deep tree built in code can still exhaust the native stack when cloned or serialized.
- A file that cannot be opened fails closed with an `OtioException` whose `Code` is `OtioReadOptions.FileOpenFailedCode`.

## FCPXML input

`OtioSharp.Adapters.Fcpx` treats FCPXML as hostile. DTD processing is off and no resolver is set, so entities, external DTDs and XInclude are never processed; a DOCTYPE with anything beyond its name is refused with `FcpxSecurityException`. `FcpxReadOptions` bounds the input size, element depth, element and attribute counts, string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied for every reference to a shared value (`MaxCopiedChars`), and stream reads stop at the limit. Time values are parsed by hand with checked ranges. Media URLs inside a document are data and are never opened. See [FCPXML adapter](FCPXML-adapter).

## Native library location

`OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat it like any other library search path and do not let untrusted users set it.

## Native binary hardening

Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and a non-executable stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows. Exported symbols are restricted to the `otio_` prefix.

## Threading

The OpenTimelineIO object graph is not thread-safe. See [Reading and writing](Reading-and-writing#behavior-notes).
