using System.Reflection;
using System.Text;
using System.Runtime.InteropServices;

namespace OtioSharp;

internal static class NativeLibraryResolver
{
    internal const string LibraryName = "otiosharp_native";

    private static int registered;

    internal static void EnsureRegistered()
    {
        if (Interlocked.Exchange(ref registered, 1) == 0)
        {
            NativeLibrary.SetDllImportResolver(typeof(NativeLibraryResolver).Assembly, Resolve);
        }
    }

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != LibraryName)
        {
            return IntPtr.Zero;
        }

        return LoadFrom(Candidates().ToList(), RuntimeIdentifier());
    }

    internal static readonly string[] SupportedRuntimeIdentifiers = ["win-x64", "linux-x64", "linux-musl-x64", "linux-arm64", "osx-arm64"];

    internal static IntPtr LoadFrom(IReadOnlyList<string> candidates, string runtimeIdentifier)
    {
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }

        throw new DllNotFoundException(MissingMessage(candidates, runtimeIdentifier));
    }

    internal static string MissingMessage(IReadOnlyList<string> searched, string runtimeIdentifier)
    {
        var message = new StringBuilder();
        message.Append("The OtioSharp native library was not found or could not be loaded. Searched exactly these locations: ");
        message.Append(string.Join("; ", searched));
        message.Append(". The operating system default library search path (current directory, PATH, system folders) is never used.");
        if (!SupportedRuntimeIdentifiers.Contains(runtimeIdentifier, StringComparer.Ordinal))
        {
            message.Append(" There is no native package for ").Append(runtimeIdentifier);
            message.Append(" and it is not supported; the supported platforms are ").Append(string.Join(", ", SupportedRuntimeIdentifiers));
            message.Append(". To run on this platform, build native/otio_c from source and point OTIOSHARP_NATIVE_DIR at the folder that holds the library.");
        }
        else
        {
            message.Append(" Restore the OtioSharp.Native package for ").Append(runtimeIdentifier);
            message.Append(", or point OTIOSHARP_NATIVE_DIR at the folder that holds a self-built library.");
        }

        return message.ToString();
    }

    private static IEnumerable<string> Candidates()
    {
        var fileName = FileName();
        var rid = RuntimeIdentifier();
        var overrideDirectory = Environment.GetEnvironmentVariable("OTIOSHARP_NATIVE_DIR");
        if (!string.IsNullOrEmpty(overrideDirectory))
        {
            yield return Path.Combine(Path.GetFullPath(overrideDirectory), fileName);
        }

        yield return Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", fileName);
        yield return Path.Combine(AppContext.BaseDirectory, fileName);
    }

    private static string FileName()
    {
        if (OperatingSystem.IsWindows())
        {
            return LibraryName + ".dll";
        }

        return OperatingSystem.IsMacOS() ? "lib" + LibraryName + ".dylib" : "lib" + LibraryName + ".so";
    }

    internal static string RuntimeIdentifier()
    {
        var architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X64 => "x64",
            var other => other.ToString().ToLowerInvariant(),
        };

        if (OperatingSystem.IsWindows())
        {
            return "win-" + architecture;
        }

        if (OperatingSystem.IsMacOS())
        {
            return "osx-" + architecture;
        }

        return (IsMusl() ? "linux-musl-" : "linux-") + architecture;
    }

    private static bool IsMusl()
    {
        return RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.OrdinalIgnoreCase)
            || File.Exists("/lib/ld-musl-x86_64.so.1")
            || File.Exists("/lib/ld-musl-aarch64.so.1");
    }
}
