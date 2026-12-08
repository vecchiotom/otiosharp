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

    [SkippableTheory]
    [InlineData(UnixFileMode.SetUser | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.OtherRead, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.OtherRead)]
    [InlineData(UnixFileMode.SetGroup | UnixFileMode.UserRead | UnixFileMode.UserWrite, UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.StickyBit | UnixFileMode.UserRead | UnixFileMode.UserWrite, UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)]
    [UnsupportedOSPlatform("windows")]
    public void SpecialBitsAreDroppedAndModesWiderThanTheUmaskAreRestored(UnixFileMode existing, UnixFileMode expected)
    {
        Skip.If(OperatingSystem.IsWindows(), "permission bits are Unix only");
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        File.WriteAllText(target, "precious");
        File.SetUnixFileMode(target, existing);
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options() with { Overwrite = true });
        Assert.Equal(expected, File.GetUnixFileMode(target));
    }

    [SkippableFact]
    [UnsupportedOSPlatform("windows")]
    public void ATemporaryFileSwappedForALinkNeverChangesTheModeOfItsTarget()
    {
        Skip.If(OperatingSystem.IsWindows(), "creating links needs privileges on Windows");
        using var sandbox = new Sandbox();
        var victim = sandbox.Combine("victim.txt");
        File.WriteAllText(victim, "mine");
        File.SetUnixFileMode(victim, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var target = sandbox.Combine("out.otioz");
        File.WriteAllText(target, "precious");
        File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
        var options = Fixtures.Options() with
        {
            Overwrite = true,
            AfterTemporaryWritten = temporary =>
            {
                File.Delete(temporary);
                File.CreateSymbolicLink(temporary, victim);
            },
        };
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, options);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(victim));
        Assert.Equal("mine", File.ReadAllText(victim));
    }
}
