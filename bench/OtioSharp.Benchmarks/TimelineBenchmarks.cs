using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Exporters.Json;

namespace OtioSharp.Benchmarks;

[MemoryDiagnoser]
[JsonExporterAttribute.Full]
public class TimelineBenchmarks
{
    private Timeline otioTimeline = null!;
    private Timeline edlTimeline = null!;
    private string writePath = null!;
    private string edlWritePath = null!;

    public static IEnumerable<int> SizeValues() => Operations.Sizes;

    [ParamsSource(nameof(SizeValues))]
    public int Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        otioTimeline = Operations.ReadTimeline(Operations.OtioPath(Size));
        edlTimeline = Operations.ReadEdlFile(Operations.EdlPath(Size));
        writePath = Path.Combine(Path.GetTempPath(), $"otiosharp_bench_{Environment.ProcessId}_{Size}.otio");
        edlWritePath = Path.ChangeExtension(writePath, ".edl");
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        otioTimeline.Dispose();
        edlTimeline.Dispose();
        File.Delete(writePath);
        File.Delete(edlWritePath);
    }

    [Benchmark]
    public void ReadOtio()
    {
        using var timeline = Operations.ReadTimeline(Operations.OtioPath(Size));
    }

    [Benchmark]
    public void WriteOtio() => Operations.WriteTimeline(otioTimeline, writePath);

    [Benchmark]
    public (int Count, long Checksum) WalkClips() => Operations.WalkTimeline(otioTimeline);

    [Benchmark]
    public void ReadEdl()
    {
        using var timeline = Operations.ReadEdlFile(Operations.EdlPath(Size));
    }

    [Benchmark]
    public void WriteEdl() => Operations.WriteEdlFile(edlTimeline, edlWritePath);
}
