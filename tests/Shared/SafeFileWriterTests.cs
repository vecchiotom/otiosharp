using System.Text;
using OtioSharp.Internal;
using Xunit;

namespace OtioSharp.SharedTests;

[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SafeFileWriterTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "otiosharp_safewrite_" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(work, true);

    private static void Text(Stream stream, string text) => stream.Write(Encoding.UTF8.GetBytes(text));

    private string Combine(string name) => Path.Combine(work, name);

    private string[] Leftovers() => Directory.GetFileSystemEntries(work).Select(Path.GetFileName).Cast<string>().Order().ToArray();

    [Fact]
    public void The_temporary_file_is_owner_only_from_creation()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var seen = new List<UnixFileMode>();
        var path = Combine("out.txt");

        SafeFileWriter.Write(path, stream =>
        {
            Text(stream, "x");
            stream.Flush();
            seen.AddRange(Directory.GetFiles(work).Where(file => file != path).Select(file => File.GetUnixFileMode(file)));
        });

        Assert.Equal([OwnerOnly], seen);
        Assert.Equal("x", File.ReadAllText(path));
        Assert.Equal(["out.txt"], Leftovers());
    }

    [Theory]
    [InlineData(0x1A4, 0x1A4)]
    [InlineData(0x180, 0x180)]
    [InlineData(0x1A0, 0x1A0)]
    [InlineData(0x1ED, 0x1ED)]
    [InlineData(0x1FF, 0x1ED)]
    [InlineData(0x9ED, 0x1ED)]
    [InlineData(0x5ED, 0x1ED)]
    [InlineData(0xBFF, 0x1ED)]
    public void An_existing_file_keeps_its_mode_under_the_ceiling(int existing, int expected)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Combine("out.txt");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, (UnixFileMode)existing);

        SafeFileWriter.Write(path, stream => Text(stream, "new"));

        Assert.Equal((UnixFileMode)expected, File.GetUnixFileMode(path));
        Assert.Equal("new", File.ReadAllText(path));
    }

    [Fact]
    public void A_missing_destination_is_owner_only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Combine("fresh.txt");

        SafeFileWriter.Write(path, stream => Text(stream, "new"));

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(path));
    }

    [Fact]
    public void A_symbolic_link_is_replaced_and_its_target_is_left_alone()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var target = Combine("target.txt");
        var link = Combine("link.txt");
        File.WriteAllText(target, "mine");
        File.SetUnixFileMode(target, (UnixFileMode)0x1ED);
        File.CreateSymbolicLink(link, target);

        SafeFileWriter.Write(link, stream => Text(stream, "new"));

        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.Equal("new", File.ReadAllText(link));
        Assert.Equal(OwnerOnly, File.GetUnixFileMode(link));
        Assert.Equal("mine", File.ReadAllText(target));
        Assert.Equal((UnixFileMode)0x1ED, File.GetUnixFileMode(target));
    }

    [Fact]
    public void A_dangling_link_is_replaced()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var link = Combine("link.txt");
        var missing = Combine("missing.txt");
        File.CreateSymbolicLink(link, missing);

        SafeFileWriter.Write(link, stream => Text(stream, "new"));

        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.Equal("new", File.ReadAllText(link));
        Assert.False(File.Exists(missing));
        Assert.Equal(OwnerOnly, File.GetUnixFileMode(link));
    }

    [Fact]
    public void A_directory_destination_fails_and_leaves_nothing_behind()
    {
        var directory = Combine("folder");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "inner.txt"), "keep");

        Assert.ThrowsAny<Exception>(() => SafeFileWriter.Write(directory, stream => Text(stream, "new")));

        Assert.Equal(["folder"], Leftovers());
        Assert.Equal("keep", File.ReadAllText(Path.Combine(directory, "inner.txt")));
    }

    [Fact]
    public void A_file_with_the_temporary_name_is_kept_and_the_write_retries_under_another_name()
    {
        var taken = Combine(".taken.tmp");
        File.WriteAllText(taken, "not mine");
        var path = Combine("out.txt");
        var attempts = new List<int>();

        SafeFileWriter.Write(path, stream => Text(stream, "new"), temporaryNames: attempt =>
        {
            attempts.Add(attempt);
            return attempt == 0 ? ".taken.tmp" : ".free.tmp";
        });

        Assert.Equal([0, 1], attempts);
        Assert.Equal("not mine", File.ReadAllText(taken));
        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal([".taken.tmp", "out.txt"], Leftovers());
    }

    [Fact]
    public void A_link_with_the_temporary_name_is_kept_and_the_write_retries()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var taken = Combine(".taken.tmp");
        var elsewhere = Combine("elsewhere.txt");
        File.CreateSymbolicLink(taken, elsewhere);
        var path = Combine("out.txt");

        SafeFileWriter.Write(path, stream => Text(stream, "new"), temporaryNames: attempt => attempt == 0 ? ".taken.tmp" : ".free.tmp");

        Assert.Equal(elsewhere, new FileInfo(taken).LinkTarget);
        Assert.False(File.Exists(elsewhere));
        Assert.Equal("new", File.ReadAllText(path));
    }

    [Fact]
    public void Every_attempt_colliding_throws_after_a_bounded_number_of_tries_and_deletes_nothing()
    {
        var attempts = 0;
        for (var index = 0; index < SafeFileWriter.MaxTemporaryAttempts; index++)
        {
            File.WriteAllText(Combine($".taken{index}.tmp"), $"not mine {index}");
        }

        var path = Combine("out.txt");
        File.WriteAllText(path, "old");

        Assert.ThrowsAny<IOException>(() => SafeFileWriter.Write(path, stream => Text(stream, "new"), temporaryNames: attempt =>
        {
            attempts++;
            return $".taken{attempt}.tmp";
        }));

        Assert.Equal(SafeFileWriter.MaxTemporaryAttempts, attempts);
        Assert.Equal("old", File.ReadAllText(path));
        for (var index = 0; index < SafeFileWriter.MaxTemporaryAttempts; index++)
        {
            Assert.Equal($"not mine {index}", File.ReadAllText(Combine($".taken{index}.tmp")));
        }
    }

    [Fact]
    public void A_failed_write_leaves_the_destination_unchanged_and_no_temporary_file()
    {
        var path = Combine("out.txt");
        File.WriteAllText(path, "old");

        Assert.Throws<InvalidOperationException>(() => SafeFileWriter.Write(path, stream =>
        {
            Text(stream, "partial");
            throw new InvalidOperationException("boom");
        }));

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["out.txt"], Leftovers());
    }

    [Fact]
    public void A_link_swapped_in_before_the_mode_is_read_cannot_lend_its_target_mode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Combine("out.txt");
        var target = Combine("target.txt");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, (UnixFileMode)0x1A4);
        File.WriteAllText(target, "mine");
        File.SetUnixFileMode(target, (UnixFileMode)0x1ED);

        SafeFileWriter.Write(path, stream => Text(stream, "new"), beforeModeRead: destination =>
        {
            File.Delete(destination);
            File.CreateSymbolicLink(destination, target);
        });

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(path));
        Assert.Equal("mine", File.ReadAllText(target));
        Assert.Equal((UnixFileMode)0x1ED, File.GetUnixFileMode(target));
    }

    [Fact]
    public void An_unreadable_destination_gets_the_owner_only_mode_unless_the_process_is_privileged()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Combine("out.txt");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, UnixFileMode.None);

        SafeFileWriter.Write(path, stream => Text(stream, "new"));

        Assert.Equal(Environment.IsPrivilegedProcess ? UnixFileMode.None : OwnerOnly, File.GetUnixFileMode(path));
        Assert.Equal("new", File.ReadAllText(path));
    }

    [Fact]
    public void A_temporary_file_swapped_for_a_link_never_changes_the_mode_of_the_link_target()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Combine("out.txt");
        var victim = Combine("victim.txt");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, (UnixFileMode)0x1ED);
        File.WriteAllText(victim, "mine");
        File.SetUnixFileMode(victim, (UnixFileMode)0x180);

        Assert.ThrowsAny<IOException>(() => SafeFileWriter.Write(path, stream => Text(stream, "new"), afterCreate: temporary =>
        {
            File.Delete(temporary);
            File.CreateSymbolicLink(temporary, victim);
        }));

        Assert.Equal((UnixFileMode)0x180, File.GetUnixFileMode(victim));
        Assert.Equal("mine", File.ReadAllText(victim));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal((UnixFileMode)0x1ED, File.GetUnixFileMode(path));
        Assert.Equal(["out.txt", "victim.txt"], Leftovers());
    }

    [Fact]
    public async Task A_fifo_destination_is_replaced_without_blocking_by_an_owner_only_regular_file()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Combine("pipe");
        using (var make = System.Diagnostics.Process.Start("mkfifo", path))
        {
            make.WaitForExit();
            Assert.Equal(0, make.ExitCode);
        }

        var write = Task.Run(() => SafeFileWriter.Write(path, stream => Text(stream, "new")));

        Assert.Same(write, await Task.WhenAny(write, Task.Delay(TimeSpan.FromSeconds(20))));
        await write;
        Assert.Equal(OwnerOnly, File.GetUnixFileMode(path));
        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(["pipe"], Leftovers());
    }

    [Fact]
    public void A_directory_and_a_fifo_give_the_owner_only_mode_and_a_device_keeps_its_masked_mode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Combine("folder");
        Directory.CreateDirectory(directory);
        var pipe = Combine("pipe");
        using (var make = System.Diagnostics.Process.Start("mkfifo", pipe))
        {
            make.WaitForExit();
        }

        Assert.Equal(OwnerOnly, SafeFileWriter.ReplacementMode(directory));
        Assert.Equal(OwnerOnly, SafeFileWriter.ReplacementMode(pipe));
        Assert.Equal(File.GetUnixFileMode("/dev/null") & SafeFileWriter.Ceiling, SafeFileWriter.ReplacementMode("/dev/null"));
    }

    [Theory]
    [InlineData("Linux", "X64", 0x20000, 0x800, 0x80000)]
    [InlineData("Linux", "Arm64", 0x8000, 0x800, 0x80000)]
    [InlineData("MacOS", "Arm64", 0x100, 0x4, 0x1000000)]
    public void The_open_flags_of_each_verified_platform_are_fixed(string family, string architecture, int noFollow, int nonBlock, int closeOnExec)
    {
        Assert.Equal(new SafeFileWriter.OpenFlags(noFollow, nonBlock, closeOnExec), SafeFileWriter.OpenFlagsFor(Enum.Parse<SafeFileWriter.UnixFamily>(family), Enum.Parse<System.Runtime.InteropServices.Architecture>(architecture)));
    }

    [Theory]
    [InlineData("Linux", "Arm")]
    [InlineData("Linux", "X86")]
    [InlineData("Linux", "S390x")]
    [InlineData("Linux", "Armv6")]
    [InlineData("MacOS", "X64")]
    [InlineData("Other", "X64")]
    [InlineData("Other", "Arm64")]
    public void Every_other_platform_has_no_flags_and_falls_back_to_the_owner_only_mode(string family, string architecture)
    {
        Assert.Null(SafeFileWriter.OpenFlagsFor(Enum.Parse<SafeFileWriter.UnixFamily>(family), Enum.Parse<System.Runtime.InteropServices.Architecture>(architecture)));
    }

    [Fact]
    public void The_no_follow_open_refuses_a_link_and_opens_a_regular_file()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var file = Combine("file.txt");
        var link = Combine("link.txt");
        File.WriteAllText(file, "x");
        File.CreateSymbolicLink(link, file);

        var viaLink = SafeFileWriter.OpenNoFollow(link);
        var viaFile = SafeFileWriter.OpenNoFollow(file);
        if (viaFile >= 0)
        {
            new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)viaFile, true).Dispose();
        }

        if (viaLink >= 0)
        {
            new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)viaLink, true).Dispose();
        }

        Assert.True(viaFile >= 0, "a regular file must open on a verified platform");
        Assert.True(viaLink < 0, "a link must be refused");
    }
}
