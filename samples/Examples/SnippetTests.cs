using System.Text.RegularExpressions;
using Xunit;

namespace Examples;

public class SnippetTests
{
    private static string Run(Action snippet)
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        var original = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            snippet();
        }
        finally
        {
            Console.SetOut(original);
        }

        return captured.ToString();
    }

    [Fact]
    public void Read_file_prints_name_and_duration()
    {
        var output = Run(Snippets.ReadFile);

        Assert.Contains("Figure 1 - Simple Cut List", output);
    }

    [Fact]
    public void Walk_timeline_lists_every_clip()
    {
        var output = Run(Snippets.WalkTimeline);

        Assert.Contains("Track-001 (Video)", output);
        Assert.Contains("Clip-001 starts at 00:00:00:00", output);
        Assert.Contains("Clip-004", output);
    }

    [Fact]
    public void Read_limits_refuse_a_document_that_is_too_large()
    {
        var output = Run(Snippets.ReadWithLimits);

        Assert.Contains("refused: code 8", output);
    }

    [Fact]
    public void Build_and_write_produces_a_readable_file()
    {
        var output = Run(Snippets.BuildAndWrite);

        Assert.Contains("duration: 2 s", output);
        using var again = (OtioSharp.Timeline)OtioSharp.OtioObject.ReadFile("my_cut.otio");
        Assert.Equal("my cut", again.Name);
        Assert.Single(again.FindClips());
    }

    [Fact]
    public void Edl_round_trip_keeps_the_clips()
    {
        var output = Run(EdlSnippets.ReadAndWriteEdl);

        Assert.Contains("1 clip, 2 s", output);
    }

    [Fact]
    public void Bundle_snippet_packs_the_media_and_rewrites_the_reference()
    {
        var output = Run(BundleSnippets.WriteAndReadBundle);

        Assert.Contains("media/shot1.mov", output);
    }

    [Fact]
    public void Fcpx_round_trip_keeps_the_clips()
    {
        var output = Run(FcpxSnippets.ReadAndWriteFcpx);

        Assert.Contains("1 clip, 2 s", output);
    }

    [Fact]
    public void Readme_fences_match_the_sample_source()
    {
        var root = FindRepositoryRoot();
        var documents = new[] { Path.Combine(root, "README.md") }
            .Concat(Directory.GetFiles(Path.Combine(root, "docs", "wiki"), "*.md"))
            .Select(File.ReadAllText)
            .ToList();
        var readme = string.Join("\n", documents);
        var sources = Directory.GetFiles(Path.Combine(root, "samples", "Examples"), "*Snippets.cs")
            .Select(File.ReadAllText)
            .ToList();

        var fences = Regex.Matches(readme, @"```csharp readme:(?<name>[\w-]+)\r?\n(?<body>.*?)```", RegexOptions.Singleline);
        Assert.NotEmpty(fences);
        foreach (Match fence in fences)
        {
            var name = fence.Groups["name"].Value;
            var expected = Normalize(fence.Groups["body"].Value);
            var actual = sources.Select(source => Region(source, name)).FirstOrDefault(region => region is not null);
            Assert.True(actual is not null, $"No region readme:{name} in samples/Examples.");
            Assert.Equal(expected, Normalize(actual!));
        }

        var regionNames = sources.SelectMany(source => Regex.Matches(source, @"#region readme:(?<name>[\w-]+)").Select(m => m.Groups["name"].Value));
        foreach (var name in regionNames)
        {
            Assert.Contains($"```csharp readme:{name}", readme);
        }
    }

    private static string? Region(string source, string name)
    {
        var match = Regex.Match(source, $@"#region readme:{Regex.Escape(name)}\r?\n(?<body>.*?)#endregion", RegexOptions.Singleline);
        return match.Success ? match.Groups["body"].Value : null;
    }

    private static string Normalize(string text)
    {
        var lines = text.Replace("\r\n", "\n").TrimEnd().Split('\n');
        var indent = lines.Where(line => line.Trim().Length > 0).Min(line => line.Length - line.TrimStart().Length);
        return string.Join("\n", lines.Select(line => line.Length >= indent ? line[indent..].TrimEnd() : string.Empty));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OtioSharp.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("OtioSharp.sln not found above the test output.");
    }
}
