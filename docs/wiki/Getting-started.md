# Getting started

Install the package. It depends on one native package per platform, so the right library is restored for you.

```bash
dotnet add package OtioSharp --prerelease
```

Packages are published as `0.1.0-preview.N`, so `--prerelease` is required. The library targets `net8.0` and `net10.0`.

Read a file and print its name and duration:

```csharp readme:read-file
using var timeline = (Timeline)OtioObject.ReadFile("simple_cut.otio");
Console.WriteLine($"{timeline.Name}: {timeline.Duration.ToSeconds()} s");
```

Next: [Reading and writing](Reading-and-writing), or the [API reference](API-reference).

If the native library cannot be loaded, see [Native packages and platforms](Native-packages-and-platforms).
