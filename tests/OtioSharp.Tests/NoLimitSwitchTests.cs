using System.Text.RegularExpressions;
using Xunit;

namespace OtioSharp.Tests;

public sealed class RepositorySourcesFactAttribute : FactAttribute
{
    public RepositorySourcesFactAttribute()
    {
        if (NoLimitSwitchTests.FindRoot() is null)
        {
            Skip = "Repository sources not found from the test assembly location.";
        }
    }
}

public class NoLimitSwitchTests
{
    private const string AllowedEnvironmentReader = "src/OtioSharp/NativeLibraryResolver.cs";

    private static readonly Regex NativeEnvironmentRead = new(@"\b(std::)?(secure_getenv|_wgetenv|getenv|_dupenv_s|_wdupenv_s)\b", RegexOptions.Compiled);

    private static readonly Regex ManagedEnvironmentRead = new(@"Environment\s*\.\s*(GetEnvironmentVariable|GetEnvironmentVariables|ExpandEnvironmentVariables)", RegexOptions.Compiled);

    private static readonly Regex SuspiciousName = new("\"[A-Za-z0-9_]*(LIMIT|SCAN|SKIP|DISABLE)[A-Za-z0-9_]*\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal static string? FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OtioSharp.sln")) && Directory.Exists(Path.Combine(directory.FullName, "native", "otio_c")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static IEnumerable<(string Relative, string Text)> Sources(string root, string folder, params string[] extensions)
    {
        var start = Path.Combine(root, folder);
        foreach (var file in Directory.EnumerateFiles(start, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/") || !extensions.Contains(Path.GetExtension(file)))
            {
                continue;
            }

            yield return (relative, File.ReadAllText(file));
        }
    }

    [RepositorySourcesFact]
    public void The_native_shim_never_reads_the_environment()
    {
        var root = FindRoot()!;
        var hits = Sources(root, "native/otio_c", ".cpp", ".h", ".hpp", ".c")
            .Where(source => NativeEnvironmentRead.IsMatch(source.Text))
            .Select(source => source.Relative)
            .ToList();

        Assert.Empty(hits);
    }

    [RepositorySourcesFact]
    public void Only_the_native_library_resolver_reads_the_environment_in_the_managed_sources()
    {
        var root = FindRoot()!;
        var hits = Sources(root, "src", ".cs")
            .Where(source => ManagedEnvironmentRead.IsMatch(source.Text))
            .Select(source => source.Relative)
            .ToList();

        Assert.Equal([AllowedEnvironmentReader], hits);
        Assert.DoesNotContain("OtioSharp/OtioReadOptions.cs", string.Join(',', hits));
        Assert.DoesNotContain("OtioSharp/OtioObject.cs", string.Join(',', hits));
    }

    [RepositorySourcesFact]
    public void No_environment_variable_that_could_switch_a_limit_off_is_named_in_the_sources()
    {
        var root = FindRoot()!;
        var hits = Sources(root, "src", ".cs")
            .Concat(Sources(root, "native/otio_c", ".cpp", ".h", ".hpp", ".c"))
            .Where(source => NativeEnvironmentRead.IsMatch(source.Text) || ManagedEnvironmentRead.IsMatch(source.Text))
            .Where(source => SuspiciousName.IsMatch(source.Text))
            .Select(source => source.Relative)
            .ToList();

        Assert.Empty(hits);
    }
}
