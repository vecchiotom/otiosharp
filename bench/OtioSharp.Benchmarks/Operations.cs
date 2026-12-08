using OtioSharp.Adapters.Cmx3600;

namespace OtioSharp.Benchmarks;

public static class Operations
{
    public const string ReadOtio = "read_otio";
    public const string WriteOtio = "write_otio";
    public const string WalkClips = "walk_clips";
    public const string ReadEdl = "read_edl";
    public const string WriteEdl = "write_edl";

    public static readonly string[] All = [ReadOtio, WriteOtio, WalkClips, ReadEdl, WriteEdl];

    public static string InputsDirectory => Environment.GetEnvironmentVariable("BENCH_INPUTS") ?? Path.Combine("bench", "inputs");

    public static int[] Sizes
    {
        get
        {
            var text = Environment.GetEnvironmentVariable("BENCH_SIZES") ?? "10,1000,50000";
            return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
        }
    }

    public static string OtioPath(int size) => Path.Combine(InputsDirectory, $"timeline_{size}.otio");

    public static string EdlPath(int size) => Path.Combine(InputsDirectory, $"timeline_{size}.edl");

    public const long ReadLimitBytes = 512L * 1024 * 1024;

    public static OtioReadOptions OtioReadOptions { get; } = OtioSharp.OtioReadOptions.Default with
    {
        MaxBytes = ReadLimitBytes,
        MaxObjects = 4_000_000,
        MaxValues = 60_000_000,
        MaxWork = 4_000_000_000,
    };

    public static Timeline ReadTimeline(string path) => (Timeline)OtioObject.ReadFile(path, OtioReadOptions);

    public static Timeline ReadEdlFile(string path) => Cmx3600.ReadFile(path, new Cmx3600ReadOptions { Rate = 24, MaxBytes = ReadLimitBytes });

    public static void WriteTimeline(Timeline timeline, string path) => File.WriteAllText(path, timeline.ToJson());

    public static void WriteEdlFile(Timeline timeline, string path) => Cmx3600.WriteFile(timeline, path, new Cmx3600WriteOptions { Style = Cmx3600Style.Avid });

    public static (int Count, long Checksum) WalkTimeline(Timeline timeline)
    {
        long checksum = 0;
        var clips = timeline.FindClips();
        foreach (var clip in clips)
        {
            checksum += clip.Name.Length;
            checksum += (long)clip.SourceRange!.Value.Duration.Value;
        }

        return (clips.Count, checksum);
    }
}
