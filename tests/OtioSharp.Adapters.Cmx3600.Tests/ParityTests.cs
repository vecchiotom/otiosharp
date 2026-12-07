using System.Text.Json;
using Xunit;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public class ParityTests
{
    private static readonly Dictionary<string, Type> ErrorTypes = new()
    {
        ["EDLParseError"] = typeof(EdlParseException),
        ["NotSupportedError"] = typeof(EdlNotSupportedException),
    };

    private static readonly Dictionary<string, Type> InternalPythonErrors = new()
    {
        ["TypeError"] = typeof(EdlNotSupportedException),
        ["AttributeError"] = typeof(EdlNotSupportedException),
        ["IndexError"] = typeof(EdlNotSupportedException),
        ["ZeroDivisionError"] = typeof(EdlNotSupportedException),
        ["ValueError"] = typeof(EdlNotSupportedException),
    };

    private static readonly Dictionary<string, Type> KnownDeviations = new()
    {
        ["write.transition_before_gap"] = typeof(EdlTimecodeException),
        ["read.inline_error_bad_frame_number"] = typeof(EdlTimecodeException),
        ["read.timecode_mismatch_rate24"] = typeof(EdlTimecodeException),
        ["read.inline_error_bad_timecode"] = typeof(EdlTimecodeException),
        ["read.inline_m2_bad_speed"] = typeof(EdlParseException),
        ["read.inline_error_split_truncated"] = typeof(EdlParseException),
    };

    private static readonly HashSet<string> MessageDeviations = ["write.time_effect"];

    public static IEnumerable<object[]> ReadIds() => ParityManifest.ReadIds();

    public static IEnumerable<object[]> WriteIds() => ParityManifest.WriteIds();

    [Fact]
    public void The_manifest_covers_every_upstream_edl_fixture()
    {
        var fixtures = Directory.EnumerateFiles(Path.Combine(ParityManifest.Root, "fixtures"), "*.edl").Select(Path.GetFileName).ToHashSet();
        var read = ParityManifest.Cases.Where(c => c.Kind == "read").Select(c => Path.GetFileName(c.Input)).ToHashSet();
        Assert.Empty(fixtures.Except(read));
        Assert.True(fixtures.Count >= 18);
    }

    [Theory]
    [MemberData(nameof(ReadIds))]
    public void Read_matches_the_python_adapter(string id)
    {
        var parity = ParityManifest.Get(id);
        var options = new Cmx3600ReadOptions
        {
            Rate = parity.Options.GetProperty("rate").GetDouble(),
            IgnoreTimecodeMismatch = parity.Options.GetProperty("ignore_timecode_mismatch").GetBoolean(),
        };

        if (parity.ExpectType == "error")
        {
            AssertRaises(parity, () => Cmx3600.ReadFile(ParityManifest.PathOf(parity.Input), options));
            return;
        }

        var actual = (Timeline)OtioObject.ReadString(Cmx3600.ReadFile(ParityManifest.PathOf(parity.Input), options).ToJson());
        var expected = (Timeline)OtioObject.ReadFile(ParityManifest.PathOf(parity.ExpectFile!));
        Assert.True(actual.IsEquivalentTo(expected), "Not equivalent to the oracle output.\n" + FirstDifference(actual.ToJson(1), expected.ToJson(1)));
    }

    [Theory]
    [MemberData(nameof(WriteIds))]
    public void Write_matches_the_python_adapter(string id)
    {
        var parity = ParityManifest.Get(id);
        var timeline = (Timeline)OtioObject.ReadFile(ParityManifest.PathOf(parity.Input));

        if (parity.ExpectType == "error")
        {
            AssertRaises(parity, () => Cmx3600.Write(timeline, WriteOptionsFrom(parity.Options)));
            return;
        }

        var options = WriteOptionsFrom(parity.Options);

        var expected = File.ReadAllText(ParityManifest.PathOf(parity.ExpectFile!));
        Assert.Equal(Normalize(expected), Normalize(Cmx3600.Write(timeline, options)));
    }

    [Fact]
    public void Write_does_not_modify_the_timeline()
    {
        var parity = ParityManifest.Get("write.transition_premiere");
        var timeline = (Timeline)OtioObject.ReadFile(ParityManifest.PathOf(parity.Input));
        var before = timeline.ToJson();
        _ = Cmx3600.Write(timeline, WriteOptionsFrom(parity.Options));
        Assert.Equal(before, timeline.ToJson());
    }

    private static string FirstDifference(string actual, string expected)
    {
        var left = actual.Split('\n');
        var right = expected.Split('\n');
        for (var index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            if (left[index] != right[index])
            {
                var from = Math.Max(0, index - 12);
                return $"line {index}\nactual:\n{string.Join('\n', left[from..(index + 3)])}\nexpected:\n{string.Join('\n', right[from..(index + 3)])}";
            }
        }

        return $"lengths differ: {left.Length} vs {right.Length}";
    }

    internal static string Normalize(string text) =>
        string.Join("\n", text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(line => line.TrimEnd(' ', '\t'))).TrimEnd('\n') + "\n";

    private static Cmx3600WriteOptions WriteOptionsFrom(JsonElement options)
    {
        var rate = options.GetProperty("rate");
        var reelLength = options.GetProperty("reelname_len");
        return new Cmx3600WriteOptions
        {
            Rate = rate.ValueKind == JsonValueKind.Null ? null : rate.GetDouble(),
            Style = Cmx3600Styles.Parse(options.GetProperty("style").GetString()!),
            ReelNameLength = reelLength.ValueKind == JsonValueKind.Null ? null : reelLength.GetInt32(),
        };
    }

    private static void AssertRaises(ParityCase parity, Action action)
    {
        var error = Record.Exception(action);
        Assert.NotNull(error);
        Assert.IsAssignableFrom<EdlException>(error);
        if (KnownDeviations.TryGetValue(parity.Id, out var deviation))
        {
            Assert.IsType(deviation, error);
        }
        else if (ErrorTypes.TryGetValue(parity.ExpectPython!, out var expectedType))
        {
            Assert.IsType(expectedType, error);
            if (!MessageDeviations.Contains(parity.Id))
            {
                Assert.Equal(parity.ExpectMessage, error!.Message);
            }
        }
        else
        {
            Assert.True(InternalPythonErrors.TryGetValue(parity.ExpectPython!, out var mapped), $"The Python error '{parity.ExpectPython}' of {parity.Id} has no expected exception type.");
            Assert.IsType(mapped!, error);
        }
    }
}
