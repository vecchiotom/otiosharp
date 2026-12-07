namespace OtioSharp;

/// <summary>An object with a name and a metadata dictionary.</summary>
public abstract class MetadataObject : OtioObject
{
    private protected MetadataObject(string schemaName)
        : base(schemaName)
    {
    }

    private protected MetadataObject(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string Name
    {
        get => GetString("name");
        set => SetString("name", value);
    }

    public IDictionary<string, object?> Metadata => new OtioDictionary(this, "metadata");
}

/// <summary>Anything that can be a child of a composition.</summary>
public abstract class Composable : MetadataObject
{
    private protected Composable(string schemaName)
        : base(schemaName)
    {
    }

    private protected Composable(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public Composition? Parent => GetObject<Composition>("parent");

    public RationalTime Duration => GetTime("duration")!.Value;

    public TimeRange RangeInParent => GetRange("range_in_parent")
        ?? throw new InvalidOperationException("The object has no parent.");

    public TimeRange? TrimmedRangeInParent => GetRange("trimmed_range_in_parent");
}

/// <summary>A composable with a source range, effects and markers.</summary>
public abstract class Item : Composable
{
    private protected Item(string schemaName)
        : base(schemaName)
    {
    }

    private protected Item(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public TimeRange? SourceRange
    {
        get => GetRange("source_range");
        set => SetRange("source_range", value);
    }

    public bool Enabled
    {
        get => GetBool("enabled");
        set => SetBool("enabled", value);
    }

    public TimeRange AvailableRange => GetRange("available_range")!.Value;

    public TimeRange TrimmedRange => GetRange("trimmed_range")!.Value;

    public TimeRange VisibleRange => GetRange("visible_range")!.Value;

    public OtioList<Effect> Effects => new(this, "effects");

    public OtioList<Marker> Markers => new(this, "markers");
}

public sealed class Gap : Item
{
    public Gap()
        : base("Gap")
    {
    }

    internal Gap(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

public sealed class Clip : Item
{
    public Clip()
        : base("Clip")
    {
    }

    internal Clip(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public MediaReference? MediaReference
    {
        get => GetObject<MediaReference>("media_reference");
        set => SetObject("media_reference", value);
    }

    /// <summary>The named media references of this clip (Clip.2). Setting <see cref="ActiveMediaReferenceKey"/> to a key outside the map throws.</summary>
    public OtioMediaReferences MediaReferences => new(this);

    public string ActiveMediaReferenceKey
    {
        get => GetString("active_media_reference_key");
        set => SetString("active_media_reference_key", value);
    }
}

/// <summary>A composition of children laid out in time.</summary>
public abstract class Composition : Item
{
    private protected Composition(string schemaName)
        : base(schemaName)
    {
    }

    private protected Composition(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public OtioList<Composable> Children => new(this, "children");

    public TimeRange RangeOfChildAtIndex(int index)
    {
        using var pin = Pin();
        return RangeOfChild(pin.Handle, index);
    }

    public IEnumerable<Clip> EachClip() => FindClips();

    public IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false) =>
        FindClipsCore(searchRange, shallowSearch);

    private static unsafe TimeRange RangeOfChild(IntPtr handle, int index)
    {
        NativeError error = default;
        TimeRange range;
        error.ThrowIfFailed(NativeMethods.RangeOfChildAtIndex(handle, index, &range, &error));
        return range;
    }
}

public sealed class Stack : Composition
{
    public Stack()
        : base("Stack")
    {
    }

    internal Stack(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

public sealed class Track : Composition
{
    public Track()
        : base("Track")
    {
    }

    internal Track(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string Kind
    {
        get => GetString("kind");
        set => SetString("kind", value);
    }
}

public sealed class Timeline : MetadataObject
{
    public Timeline()
        : base("Timeline")
    {
    }

    internal Timeline(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public Stack Tracks
    {
        get => GetObject<Stack>("tracks")!;
        set => SetObject("tracks", value);
    }

    public RationalTime? GlobalStartTime
    {
        get => GetTime("global_start_time");
        set => SetTime("global_start_time", value);
    }

    public RationalTime Duration => GetTime("duration")!.Value;

    public IEnumerable<Clip> EachClip() => FindClips();

    public IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false) =>
        FindClipsCore(searchRange, shallowSearch);
}

public sealed class Transition : Composable
{
    public Transition()
        : base("Transition")
    {
    }

    internal Transition(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string TransitionType
    {
        get => GetString("transition_type");
        set => SetString("transition_type", value);
    }

    public RationalTime InOffset
    {
        get => GetTime("in_offset")!.Value;
        set => SetTime("in_offset", value);
    }

    public RationalTime OutOffset
    {
        get => GetTime("out_offset")!.Value;
        set => SetTime("out_offset", value);
    }
}

public sealed class Marker : MetadataObject
{
    public Marker()
        : base("Marker")
    {
    }

    internal Marker(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string Color
    {
        get => GetString("color");
        set => SetString("color", value);
    }

    public string Comment
    {
        get => GetString("comment");
        set => SetString("comment", value);
    }

    public TimeRange MarkedRange
    {
        get => GetRange("marked_range")!.Value;
        set => SetRange("marked_range", value);
    }
}

public class Effect : MetadataObject
{
    public Effect()
        : base("Effect")
    {
    }

    internal Effect(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    private protected Effect(string schemaName)
        : base(schemaName)
    {
    }

    public string EffectName
    {
        get => GetString("effect_name");
        set => SetString("effect_name", value);
    }

    public bool Enabled
    {
        get => GetBool("enabled");
        set => SetBool("enabled", value);
    }
}

/// <summary>The base schema of effects that change timing. It cannot be created from managed code; it appears when a document that contains one is read.</summary>
public class TimeEffect : Effect
{
    internal TimeEffect(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    private protected TimeEffect(string schemaName)
        : base(schemaName)
    {
    }
}

public class LinearTimeWarp : TimeEffect
{
    public LinearTimeWarp()
        : base("LinearTimeWarp")
    {
    }

    internal LinearTimeWarp(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    private protected LinearTimeWarp(string schemaName)
        : base(schemaName)
    {
    }

    public double TimeScalar
    {
        get => GetDouble("time_scalar");
        set => SetDouble("time_scalar", value);
    }
}

public sealed class FreezeFrame : LinearTimeWarp
{
    public FreezeFrame()
        : base("FreezeFrame")
    {
    }

    internal FreezeFrame(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

public abstract class MediaReference : MetadataObject
{
    private protected MediaReference(string schemaName)
        : base(schemaName)
    {
    }

    private protected MediaReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public TimeRange? AvailableRange
    {
        get => GetRange("available_range");
        set => SetRange("available_range", value);
    }
}

public sealed class ExternalReference : MediaReference
{
    public ExternalReference()
        : base("ExternalReference")
    {
    }

    internal ExternalReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string TargetUrl
    {
        get => GetString("target_url");
        set => SetString("target_url", value);
    }
}

public sealed class MissingReference : MediaReference
{
    public MissingReference()
        : base("MissingReference")
    {
    }

    internal MissingReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

public sealed class GeneratorReference : MediaReference
{
    public GeneratorReference()
        : base("GeneratorReference")
    {
    }

    internal GeneratorReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string GeneratorKind
    {
        get => GetString("generator_kind");
        set => SetString("generator_kind", value);
    }

    public IDictionary<string, object?> Parameters => new OtioDictionary(this, "parameters");
}

public enum MissingFramePolicy
{
    Error = 0,
    Hold = 1,
    Black = 2,
}

public sealed class ImageSequenceReference : MediaReference
{
    public ImageSequenceReference()
        : base("ImageSequenceReference")
    {
    }

    internal ImageSequenceReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string TargetUrlBase
    {
        get => GetString("target_url_base");
        set => SetString("target_url_base", value);
    }

    public string NamePrefix
    {
        get => GetString("name_prefix");
        set => SetString("name_prefix", value);
    }

    public string NameSuffix
    {
        get => GetString("name_suffix");
        set => SetString("name_suffix", value);
    }

    public int StartFrame
    {
        get => (int)GetInt("start_frame");
        set => SetInt("start_frame", value);
    }

    public int FrameStep
    {
        get => (int)GetInt("frame_step");
        set => SetInt("frame_step", value);
    }

    public double Rate
    {
        get => GetDouble("rate");
        set => SetDouble("rate", value);
    }

    public int FrameZeroPadding
    {
        get => (int)GetInt("frame_zero_padding");
        set => SetInt("frame_zero_padding", value);
    }

    public MissingFramePolicy MissingFramePolicy
    {
        get => (MissingFramePolicy)GetInt("missing_frame_policy");
        set => SetInt("missing_frame_policy", (long)value);
    }
}

public sealed class SerializableCollection : MetadataObject
{
    public SerializableCollection()
        : base("SerializableCollection")
    {
    }

    internal SerializableCollection(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public OtioList<OtioObject> Children => new(this, "children");

    public IEnumerable<Clip> EachClip() => FindClips();

    public IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false) =>
        FindClipsCore(searchRange, shallowSearch);
}

/// <summary>An object whose schema is not registered; it is preserved verbatim on write.</summary>
public sealed class UnknownSchema : OtioObject
{
    internal UnknownSchema(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    public string OriginalSchemaName => GetString("original_schema_name");

    public int OriginalSchemaVersion => (int)GetInt("original_schema_version");
}

internal static class SchemaRegistry
{
    internal static OtioObject Create(string schema, IntPtr native) => schema switch
    {
        "Timeline" => new Timeline(native),
        "Stack" => new Stack(native),
        "Track" => new Track(native),
        "Clip" => new Clip(native),
        "Gap" => new Gap(native),
        "Transition" => new Transition(native),
        "Marker" => new Marker(native),
        "Effect" => new Effect(native),
        "TimeEffect" => new TimeEffect(native),
        "LinearTimeWarp" => new LinearTimeWarp(native),
        "FreezeFrame" => new FreezeFrame(native),
        "ExternalReference" => new ExternalReference(native),
        "MissingReference" => new MissingReference(native),
        "GeneratorReference" => new GeneratorReference(native),
        "ImageSequenceReference" => new ImageSequenceReference(native),
        "SerializableCollection" => new SerializableCollection(native),
        _ => new UnknownSchema(native),
    };
}
