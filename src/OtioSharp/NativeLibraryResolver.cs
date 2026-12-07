using System.Reflection;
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

        foreach (var candidate in Candidates())
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }

    private static IEnumerable<string> Candidates()
    {
        var fileName = FileName();
        var rid = RuntimeIdentifier();
        var overrideDirectory = Environment.GetEnvironmentVariable("OTIOSHARP_NATIVE_DIR");
        if (!string.IsNullOrEmpty(overrideDirectory))
        {
            yield return Path.Combine(overrideDirectory, fileName);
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
