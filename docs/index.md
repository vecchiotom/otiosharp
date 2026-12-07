# OtioSharp

Unofficial .NET bindings for [OpenTimelineIO](https://github.com/AcademySoftwareFoundation/OpenTimelineIO).
Read, build and write `.otio` timelines from C# with the official C++ core and no Python at runtime.

Install with `dotnet add package OtioSharp`, then see the [API reference](xref:OtioSharp.OtioObject).

The `OtioSharp.Adapters.Cmx3600` package reads and writes CMX 3600 EDL text, see [Cmx3600](xref:OtioSharp.Adapters.Cmx3600.Cmx3600).

The `OtioSharp.Bundles` package packs a timeline and its local media into an `.otioz` archive or an `.otiod` directory, see [OtioBundle](xref:OtioSharp.Bundles.OtioBundle).
The `OtioSharp.Adapters.Fcpx` package reads and writes Final Cut Pro X FCPXML, see [Fcpx](xref:OtioSharp.Adapters.Fcpx.Fcpx).
