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

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    [UnsupportedOSPlatform("windows")]
    public void ANewBundleIsOwnerOnlyWhateverTheUmask(bool overwrite)
    {
        Skip.If(OperatingSystem.IsWindows(), "permission bits are Unix only");
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("fresh.otioz");
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options() with { Overwrite = overwrite });
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(target));
        Assert.NotNull(OtioBundle.ReadOtioz(target));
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
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead)]
    [UnsupportedOSPlatform("windows")]
    public void SpecialBitsAndGroupAndOtherWriteAreDropped(UnixFileMode existing, UnixFileMode expected)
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

    [SkippableTheory]
    [InlineData(0x1FF, 0x1ED)]
    [InlineData(0x9ED, 0x1ED)]
    [InlineData(0x5ED, 0x1ED)]
    [InlineData(0x1B4, 0x1A4)]
    [InlineData(0x180, 0x180)]
    [UnsupportedOSPlatform("windows")]
    public void TheKeptModeIsAtMostWorldReadableAndNeverGroupOrOtherWritable(int existing, int expected)
    {
        Skip.If(OperatingSystem.IsWindows(), "permission bits are Unix only");
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        File.WriteAllText(target, "precious");
        File.SetUnixFileMode(target, (UnixFileMode)existing);
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options() with { Overwrite = true });
        Assert.Equal((UnixFileMode)expected, File.GetUnixFileMode(target));
    }

    [SkippableTheory]
    [InlineData(0x9ED)]
    [InlineData(0x1B6)]
    [UnsupportedOSPlatform("windows")]
    public void ALinkAtTheDestinationGivesAPrivateModeAndItsTargetIsNotTouched(int targetMode)
    {
        Skip.If(OperatingSystem.IsWindows(), "creating links needs privileges on Windows");
        using var sandbox = new Sandbox();
        var real = sandbox.Combine("real.bin");
        File.WriteAllText(real, "precious");
        File.SetUnixFileMode(real, (UnixFileMode)targetMode);
        var link = sandbox.Combine("link.otioz");
        File.CreateSymbolicLink(link, real);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, OtioBundle.ExistingMode(link, true));
        Assert.Equal((UnixFileMode)targetMode, File.GetUnixFileMode(real));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, OtioBundle.ExistingMode(sandbox.Combine("missing.otioz"), true));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, OtioBundle.ExistingMode(real, false));
    }
}
