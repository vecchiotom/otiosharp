using System.Reflection;
using Xunit;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public class StateTests
{
    [Fact]
    public void The_adapter_exposes_no_settable_static_state()
    {
        var types = typeof(Cmx3600).Assembly.GetExportedTypes();
        var properties = types
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Static))
            .Where(property => property.SetMethod is { IsPublic: true });
        var fields = types
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => !field.IsInitOnly && !field.IsLiteral);
        Assert.Empty(properties);
        Assert.Empty(fields);
    }

    [Fact]
    public void Options_of_concurrent_callers_do_not_affect_each_other()
    {
        const string Text = "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n";
        var one = new Cmx3600ReadOptions { MaxEvents = 1 };
        var none = new Cmx3600ReadOptions { MaxBytes = 10 };
        var open = new Cmx3600ReadOptions();
        Parallel.For(0, 200, _ =>
        {
            Assert.Single(Cmx3600.ReadString(Text, one).Tracks.Children);
            Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(Text, none));
            Assert.Single(Cmx3600.ReadString(Text, open).Tracks.Children);
        });
    }
}
