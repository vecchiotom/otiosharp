using System.Text.Json;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public sealed record ParityCase(
    string Id,
    string Kind,
    string Input,
    JsonElement Options,
    string ExpectType,
    string? ExpectFile,
    string? ExpectPython,
    string? ExpectMessage)
{
    public override string ToString() => Id;
}

internal static class ParityManifest
{
    private static readonly Lazy<string> RootPath = new(FindRoot);

    private static readonly Lazy<IReadOnlyList<ParityCase>> AllCases = new(Load);

    internal static string Root => RootPath.Value;

    internal static IReadOnlyList<ParityCase> Cases => AllCases.Value;

    internal static string PathOf(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public static IEnumerable<object[]> ReadIds() => Cases.Where(c => c.Kind == "read").Select(c => new object[] { c.Id });

    public static IEnumerable<object[]> WriteIds() => Cases.Where(c => c.Kind == "write").Select(c => new object[] { c.Id });

    internal static ParityCase Get(string id) => Cases.Single(c => c.Id == id);

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "Parity", "expected", "manifest.json");
            if (File.Exists(candidate))
            {
                return Path.Combine(directory.FullName, "tests", "Parity");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("tests/Parity/expected/manifest.json not found");
    }

    private static IReadOnlyList<ParityCase> Load()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "expected", "manifest.json")));
        var cases = new List<ParityCase>();
        foreach (var entry in document.RootElement.GetProperty("cases").EnumerateArray())
        {
            var expect = entry.GetProperty("expect");
            var type = expect.GetProperty("type").GetString()!;
            cases.Add(new ParityCase(
                entry.GetProperty("id").GetString()!,
                entry.GetProperty("kind").GetString()!,
                entry.GetProperty("input").GetString()!,
                entry.GetProperty("options").Clone(),
                type,
                type == "error" ? null : expect.GetProperty("file").GetString(),
                type == "error" ? expect.GetProperty("python").GetString() : null,
                type == "error" ? expect.GetProperty("message").GetString() : null));
        }

        return cases;
    }
}
