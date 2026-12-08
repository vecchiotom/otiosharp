using System.Runtime.Versioning;

namespace OtioSharp.Bundles.Tests;

public class OverwriteTests
{
    [SkippableTheory]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)]
    [UnsupportedOSPlatform("windows")]
    public void OverwritingAnExistingBundleKeepsItsPermissions(UnixFileMode mode)
    {
        Skip.If(OperatingSystem.IsWindows(), "permission bits are Unix only");
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        File.WriteAllText(target, "precious");
        File.SetUnixFileMode(target, mode);
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options() with { Overwrite = true });
        Assert.Equal(mode, File.GetUnixFileMode(target));
        Assert.NotNull(OtioBundle.ReadOtioz(target));
        Assert.Equal(["out.otioz"], Directory.EnumerateFileSystemEntries(sandbox.Path).Select(Path.GetFileName));
    }

    [SkippableFact]
    public void OverwriteNeverFollowsALinkAtTheDestination()
    {
        Skip.If(OperatingSystem.IsWindows(), "creating links needs privileges on Windows");
        using var sandbox = new Sandbox();
        var real = sandbox.Combine("real.otioz");
        File.WriteAllText(real, "precious");
        var link = sandbox.Combine("link.otioz");
        File.CreateSymbolicLink(link, real);
        Assert.Throws<BundleDestinationException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), link, Fixtures.Options() with { Overwrite = true }));
        Assert.Equal("precious", File.ReadAllText(real));
        Assert.NotNull(new FileInfo(link).LinkTarget);
    }
}
