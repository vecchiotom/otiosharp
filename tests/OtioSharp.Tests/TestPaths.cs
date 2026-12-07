namespace OtioSharp.Tests;

internal static class TestPaths
{
    internal static string SampleData()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "native", "OpenTimelineIO", "tests", "sample_data");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("sample_data not found; initialize submodules");
    }

    internal static string Sample(string name) => Path.Combine(SampleData(), name);

    public static IEnumerable<object[]> AllSamples() =>
        Directory.EnumerateFiles(SampleData(), "*.otio").OrderBy(path => path).Select(path => new object[] { Path.GetFileName(path) });
}
