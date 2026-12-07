using System.Diagnostics;
using System.Text.Json;
using BenchmarkDotNet.Running;
using OtioSharp;
using OtioSharp.Benchmarks;

if (args.Length > 0 && args[0] == "rss")
{
    return RssMeasurement.Run(args.AsSpan(1).ToArray());
}

BenchmarkSwitcher.FromAssembly(typeof(TimelineBenchmarks).Assembly).Run(args);
return 0;

internal static class RssMeasurement
{
    private const string OneFlag = "--one";

    public static int Run(string[] args)
    {
        if (args.Length == 3 && args[0] == OneFlag)
        {
            return MeasureOne(args[1], int.Parse(args[2]));
        }

        var output = ValueAfter(args, "--out") ?? "rss_csharp.json";
        var results = new List<JsonElement>();
        foreach (var size in Operations.Sizes)
        {
            foreach (var operation in Operations.All)
            {
                var info = new ProcessStartInfo(Environment.ProcessPath!)
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                };
                if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.Ordinal))
                {
                    info.ArgumentList.Add(typeof(Operations).Assembly.Location);
                }

                info.ArgumentList.Add("rss");
                info.ArgumentList.Add(OneFlag);
                info.ArgumentList.Add(operation);
                info.ArgumentList.Add(size.ToString());
                using var process = Process.Start(info)!;
                var line = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    Console.Error.WriteLine($"rss measurement failed for {operation} {size}");
                    return 1;
                }

                results.Add(JsonDocument.Parse(line).RootElement.Clone());
            }
        }

        File.WriteAllText(output, JsonSerializer.Serialize(new { language = "csharp", results }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"wrote {output}");
        return 0;
    }

    private static string? ValueAfter(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static int MeasureOne(string operation, int size)
    {
        using var setupOtio = operation is Operations.WriteOtio or Operations.WalkClips ? Operations.ReadTimeline(Operations.OtioPath(size)) : null;
        using var setupEdl = operation == Operations.WriteEdl ? Operations.ReadEdlFile(Operations.EdlPath(size)) : null;
        var writePath = Path.Combine(Path.GetTempPath(), $"otiosharp_rss_{Environment.ProcessId}.otio");

        GC.Collect();
        ResetPeak();
        var before = CurrentRssBytes();
        switch (operation)
        {
            case Operations.ReadOtio:
                using (Operations.ReadTimeline(Operations.OtioPath(size)))
                {
                }

                break;
            case Operations.WriteOtio:
                Operations.WriteTimeline(setupOtio!, writePath);
                break;
            case Operations.WalkClips:
                Operations.WalkTimeline(setupOtio!);
                break;
            case Operations.ReadEdl:
                using (Operations.ReadEdlFile(Operations.EdlPath(size)))
                {
                }

                break;
            case Operations.WriteEdl:
                Operations.WriteEdlText(setupEdl!);
                break;
            default:
                return 2;
        }

        var peak = PeakRssBytes();
        File.Delete(writePath);
        Console.WriteLine(JsonSerializer.Serialize(new { operation, size, peak_rss_growth_bytes = Math.Max(0, peak - before) }));
        return 0;
    }

    private static void ResetPeak()
    {
        try
        {
            File.WriteAllText("/proc/self/clear_refs", "5");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static long CurrentRssBytes() => ReadStatusKilobytes("VmRSS:") * 1024;

    private static long PeakRssBytes() => ReadStatusKilobytes("VmHWM:") * 1024;

    private static long ReadStatusKilobytes(string key)
    {
        foreach (var line in File.ReadLines("/proc/self/status"))
        {
            if (line.StartsWith(key, StringComparison.Ordinal))
            {
                return long.Parse(line[key.Length..].Replace("kB", string.Empty).Trim());
            }
        }

        return 0;
    }
}
