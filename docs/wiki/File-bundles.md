# File bundles

`OtioSharp.Bundles` reads and writes OpenTimelineIO file bundles: `.otioz` (a zip archive) and `.otiod` (a directory). It is a C# port of the OpenTimelineIO `otioz` and `otiod` adapters and needs no Python.

```bash
dotnet add package OtioSharp.Bundles --prerelease
```

The snippet assumes `using OtioSharp;` and `using OtioSharp.Bundles;`. It writes a timeline and its media into an archive and reads the timeline back; the media reference now points into the `media` directory of the bundle.

```csharp readme:bundles
var work = Directory.CreateTempSubdirectory("otio-bundle-");
File.WriteAllBytes(Path.Combine(work.FullName, "shot1.mov"), [0, 1, 2, 3]);

using var timeline = new Timeline { Name = "hand-off" };
var track = new Track { Name = "V1", Kind = "Video" };
timeline.Tracks.Children.Add(track);
track.Children.Add(new Clip { Name = "shot 1", MediaReference = new ExternalReference { TargetUrl = "shot1.mov" } });

var bundle = Path.Combine(work.FullName, "hand-off.otioz");
OtioBundle.WriteOtioz(timeline, bundle, new BundleWriteOptions { MediaBaseDirectory = work.FullName, MediaRoots = [work.FullName] });

using var packed = (Timeline)OtioBundle.ReadOtioz(bundle);
var reference = (ExternalReference)packed.FindClips()[0].MediaReference!;
Console.WriteLine(reference.TargetUrl);
work.Delete(true);
```

## Entry points

- `OtioBundle.WriteOtioz` and `OtioBundle.WriteOtiod` write a bundle. The input timeline is not changed.
- `OtioBundle.ReadOtioz` reads only `content.otio` from an archive. `OtioBundle.ExtractOtioz` also unpacks the archive into an existing directory.
- `OtioBundle.ReadOtiod` reads a bundle directory; with `AbsoluteMediaReferencePaths` the media references become absolute file URLs inside it.

## Media policy

`BundleWriteOptions.MediaPolicy` mirrors the upstream `MediaReferencePolicy`:

- `ErrorIfNotFile` (default): a reference that is not an existing local file throws `NotAFileOnDiskException`.
- `MissingIfNotFile`: such a reference becomes a `MissingReference` that records `missing_reference_because` and `original_target_url` in its metadata.
- `AllMissing`: every reference becomes a missing reference and no media is copied.

Only `file:` URLs and relative paths are copied. A relative path is resolved against `MediaBaseDirectory` (default: the current directory). Nothing is fetched from the network.

Set `MediaRoots` for every timeline you did not write yourself: a timeline can name any readable file, and without roots a write refuses unless `AllowAnyLocalFile` is set. Roots are resolved once when the write is planned. Hard links inside a root are accepted on purpose.

## Names, duplicates and collisions

Media files are stored flat under `media/` by file name. Files with identical content are stored once (`DeduplicateIdenticalFiles`). Two different files with the same name throw `BundleNameCollisionException`, or get a `-2`, `-3` suffix with `NameCollisions = NameCollisionPolicy.Rename`. Names are compared case-insensitively and after Unicode normalization, so a bundle extracts the same way on every platform.

## Safety

Reading treats the archive as hostile: entry names are validated (no absolute paths, `..`, drive letters, backslashes, control characters or reserved Windows names), symbolic links and special files are refused, duplicates are refused, and `BundleLimits` bounds the entry count, the size of each entry, the total size, the compression ratio, the length and depth of entry names and the sum of all entry name lengths. Extraction never overwrites and moves its files into place only after they are all written. See [Security notes and limits](Security-notes-and-limits#file-bundles).
