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

    /// <summary>The name of the object.</summary>
    public string Name
    {
        get => GetString("name");
        set => SetString("name", value);
    }

    /// <summary>The free-form metadata dictionary of the object.</summary>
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

    /// <summary>The composition that holds this object, or null.</summary>
    public Composition? Parent => GetObject<Composition>("parent");

    /// <summary>The duration of the object.</summary>
    public RationalTime Duration => GetTime("duration")!.Value;

    /// <summary>The range this object covers in its parent.</summary>
    public TimeRange RangeInParent => GetRange("range_in_parent")
        ?? throw new InvalidOperationException("The object has no parent.");

    /// <summary>The trimmed range in the parent, or null when it has no parent.</summary>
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

    /// <summary>The part of the media used, or null to use the whole available range.</summary>
    public TimeRange? SourceRange
    {
        get => GetRange("source_range");
        set => SetRange("source_range", value);
    }

    /// <summary>Whether the object takes part in playback and rendering.</summary>
    public bool Enabled
    {
        get => GetBool("enabled");
        set => SetBool("enabled", value);
    }

    /// <summary>The range of media available.</summary>
    public TimeRange AvailableRange => GetRange("available_range")!.Value;

    /// <summary>The source range when set, otherwise the available range.</summary>
    public TimeRange TrimmedRange => GetRange("trimmed_range")!.Value;

    /// <summary>The trimmed range including transition overlaps.</summary>
    public TimeRange VisibleRange => GetRange("visible_range")!.Value;

    /// <summary>The effects applied to the item.</summary>
    public OtioList<Effect> Effects => new(this, "effects");

    /// <summary>The markers on the item.</summary>
    public OtioList<Marker> Markers => new(this, "markers");
}

/// <summary>Empty time in a track.</summary>
public sealed class Gap : Item
{
    /// <summary>Creates an empty gap.</summary>
    public Gap()
        : base("Gap")
    {
    }

    internal Gap(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

/// <summary>A segment of media in a track.</summary>
public sealed class Clip : Item
{
    /// <summary>Creates a clip with no media reference.</summary>
    public Clip()
        : base("Clip")
    {
    }

    internal Clip(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The media the clip points at.</summary>
    public MediaReference? MediaReference
    {
        get => GetObject<MediaReference>("media_reference");
        set => SetObject("media_reference", value);
    }

    /// <summary>The named media references of this clip (Clip.2). Setting <see cref="ActiveMediaReferenceKey"/> to a key outside the map throws.</summary>
    public OtioMediaReferences MediaReferences => new(this);

    /// <summary>The key of the active entry in <see cref="MediaReferences"/>.</summary>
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

    /// <summary>The children, in order.</summary>
    public OtioList<Composable> Children => new(this, "children");

    /// <summary>The range the child at <paramref name="index"/> covers inside this composition.</summary>
    public TimeRange RangeOfChildAtIndex(int index)
    {
        using var pin = Pin();
        return RangeOfChild(pin.Handle, index);
    }

    /// <summary>Every clip below this object.</summary>
    public IEnumerable<Clip> EachClip() => FindClips();

    /// <summary>Every clip below this object, optionally limited to a search range and to direct children.</summary>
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

/// <summary>A composition whose children play at the same time.</summary>
public sealed class Stack : Composition
{
    /// <summary>Creates an empty stack.</summary>
    public Stack()
        : base("Stack")
    {
    }

    internal Stack(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

/// <summary>A composition whose children play one after another.</summary>
public sealed class Track : Composition
{
    /// <summary>Creates an empty track.</summary>
    public Track()
        : base("Track")
    {
    }

    internal Track(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The kind of track, such as "Video" or "Audio".</summary>
    public string Kind
    {
        get => GetString("kind");
        set => SetString("kind", value);
    }
}

/// <summary>The root of an edit: a stack of tracks with an optional global start time.</summary>
public sealed class Timeline : MetadataObject
{
    /// <summary>Creates an empty timeline.</summary>
    public Timeline()
        : base("Timeline")
    {
    }

    internal Timeline(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The stack of tracks.</summary>
    public Stack Tracks
    {
        get => GetObject<Stack>("tracks")!;
        set => SetObject("tracks", value);
    }

    /// <summary>The timecode of the first frame, or null.</summary>
    public RationalTime? GlobalStartTime
    {
        get => GetTime("global_start_time");
        set => SetTime("global_start_time", value);
    }

    /// <summary>The duration of the object.</summary>
    public RationalTime Duration => GetTime("duration")!.Value;

    /// <summary>Every clip below this object.</summary>
    public IEnumerable<Clip> EachClip() => FindClips();

    /// <summary>Every clip below this object, optionally limited to a search range and to direct children.</summary>
    public IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false) =>
        FindClipsCore(searchRange, shallowSearch);
}

/// <summary>A transition between two neighbouring items.</summary>
public sealed class Transition : Composable
{
    /// <summary>Creates a transition with zero in and out offsets.</summary>
    public Transition()
        : base("Transition")
    {
    }

    internal Transition(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The kind of transition, such as "SMPTE_Dissolve".</summary>
    public string TransitionType
    {
        get => GetString("transition_type");
        set => SetString("transition_type", value);
    }

    /// <summary>The time the transition extends before the cut.</summary>
    public RationalTime InOffset
    {
        get => GetTime("in_offset")!.Value;
        set => SetTime("in_offset", value);
    }

    /// <summary>The time the transition extends after the cut.</summary>
    public RationalTime OutOffset
    {
        get => GetTime("out_offset")!.Value;
        set => SetTime("out_offset", value);
    }
}

/// <summary>A named range with a color and comment.</summary>
public sealed class Marker : MetadataObject
{
    /// <summary>Creates a marker.</summary>
    public Marker()
        : base("Marker")
    {
    }

    internal Marker(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The marker color name.</summary>
    public string Color
    {
        get => GetString("color");
        set => SetString("color", value);
    }

    /// <summary>The marker comment.</summary>
    public string Comment
    {
        get => GetString("comment");
        set => SetString("comment", value);
    }

    /// <summary>The range the marker covers.</summary>
    public TimeRange MarkedRange
    {
        get => GetRange("marked_range")!.Value;
        set => SetRange("marked_range", value);
    }
}

/// <summary>An effect applied to an item.</summary>
public class Effect : MetadataObject
{
    /// <summary>Creates an effect.</summary>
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

    /// <summary>The name of the effect.</summary>
    public string EffectName
    {
        get => GetString("effect_name");
        set => SetString("effect_name", value);
    }

    /// <summary>Whether the object takes part in playback and rendering.</summary>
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

/// <summary>A constant speed change.</summary>
public class LinearTimeWarp : TimeEffect
{
    /// <summary>Creates a time warp.</summary>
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

    /// <summary>The speed factor; 2 plays twice as fast.</summary>
    public double TimeScalar
    {
        get => GetDouble("time_scalar");
        set => SetDouble("time_scalar", value);
    }
}

/// <summary>Holds a single frame.</summary>
public sealed class FreezeFrame : LinearTimeWarp
{
    /// <summary>Creates a freeze frame.</summary>
    public FreezeFrame()
        : base("FreezeFrame")
    {
    }

    internal FreezeFrame(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

/// <summary>A reference to the media a clip plays.</summary>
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

    /// <summary>The range of media available.</summary>
    public TimeRange? AvailableRange
    {
        get => GetRange("available_range");
        set => SetRange("available_range", value);
    }
}

/// <summary>Media that lives at a URL.</summary>
public sealed class ExternalReference : MediaReference
{
    /// <summary>Creates a reference with no target URL and no available range.</summary>
    public ExternalReference()
        : base("ExternalReference")
    {
    }

    internal ExternalReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The URL of the media.</summary>
    public string TargetUrl
    {
        get => GetString("target_url");
        set => SetString("target_url", value);
    }
}

/// <summary>Media that is not available.</summary>
public sealed class MissingReference : MediaReference
{
    /// <summary>Creates a missing reference.</summary>
    public MissingReference()
        : base("MissingReference")
    {
    }

    internal MissingReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }
}

/// <summary>Media made by a generator, such as color bars.</summary>
public sealed class GeneratorReference : MediaReference
{
    /// <summary>Creates a generator reference.</summary>
    public GeneratorReference()
        : base("GeneratorReference")
    {
    }

    internal GeneratorReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The kind of generator.</summary>
    public string GeneratorKind
    {
        get => GetString("generator_kind");
        set => SetString("generator_kind", value);
    }

    /// <summary>The generator parameters.</summary>
    public IDictionary<string, object?> Parameters => new OtioDictionary(this, "parameters");
}

/// <summary>What to do when a frame of an image sequence is missing.</summary>
public enum MissingFramePolicy
{
    /// <summary>Fail.</summary>
    Error = 0,
    /// <summary>Repeat the previous frame.</summary>
    Hold = 1,
    /// <summary>Use a black frame.</summary>
    Black = 2,
}

/// <summary>A numbered sequence of image files.</summary>
public sealed class ImageSequenceReference : MediaReference
{
    /// <summary>Creates an image sequence reference.</summary>
    public ImageSequenceReference()
        : base("ImageSequenceReference")
    {
    }

    internal ImageSequenceReference(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The URL of the directory that holds the images.</summary>
    public string TargetUrlBase
    {
        get => GetString("target_url_base");
        set => SetString("target_url_base", value);
    }

    /// <summary>The text before the frame number in a file name.</summary>
    public string NamePrefix
    {
        get => GetString("name_prefix");
        set => SetString("name_prefix", value);
    }

    /// <summary>The text after the frame number in a file name, including the extension.</summary>
    public string NameSuffix
    {
        get => GetString("name_suffix");
        set => SetString("name_suffix", value);
    }

    /// <summary>The frame number of the first image.</summary>
    public int StartFrame
    {
        get => (int)GetInt("start_frame");
        set => SetInt("start_frame", value);
    }

    /// <summary>The step between frame numbers.</summary>
    public int FrameStep
    {
        get => (int)GetInt("frame_step");
        set => SetInt("frame_step", value);
    }

    /// <summary>The frame rate of the sequence.</summary>
    public double Rate
    {
        get => GetDouble("rate");
        set => SetDouble("rate", value);
    }

    /// <summary>The number of digits the frame number is padded to.</summary>
    public int FrameZeroPadding
    {
        get => (int)GetInt("frame_zero_padding");
        set => SetInt("frame_zero_padding", value);
    }

    /// <summary>What to do when a frame of an image sequence is missing.</summary>
    public MissingFramePolicy MissingFramePolicy
    {
        get => (MissingFramePolicy)GetInt("missing_frame_policy");
        set => SetInt("missing_frame_policy", (long)value);
    }
}

/// <summary>A plain collection of objects.</summary>
public sealed class SerializableCollection : MetadataObject
{
    /// <summary>Creates an empty collection.</summary>
    public SerializableCollection()
        : base("SerializableCollection")
    {
    }

    internal SerializableCollection(IntPtr existingHandle)
        : base(existingHandle)
    {
    }

    /// <summary>The children, in order.</summary>
    public OtioList<OtioObject> Children => new(this, "children");

    /// <summary>Every clip below this object.</summary>
    public IEnumerable<Clip> EachClip() => FindClips();

    /// <summary>Every clip below this object, optionally limited to a search range and to direct children.</summary>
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

    /// <summary>The schema name found in the document.</summary>
    public string OriginalSchemaName => GetString("original_schema_name");

    /// <summary>The schema version found in the document.</summary>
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
