using System.Text;

namespace OtioSharp;

/// <summary>Limits applied to untrusted text before it reaches the native parser.</summary>
public sealed record OtioReadOptions
{
    /// <summary>The error code raised when the nesting limit is exceeded.</summary>
    public const int NestingTooDeepCode = 7;
    /// <summary>The error code raised when the size limit is exceeded.</summary>
    public const int DocumentTooLargeCode = 8;
    /// <summary>The error code raised when a file cannot be opened.</summary>
    public const int FileOpenFailedCode = 1007;
    /// <summary>The largest nesting depth that can be configured.</summary>
    public const int MaxSupportedDepth = 1024;

    private readonly int maxDepth = DefaultMaxDepth;
    private readonly long maxBytes = 64L * 1024 * 1024;

    /// <summary>The nesting depth accepted by <see cref="Default"/>, and by metadata conversion.</summary>
    public const int DefaultMaxDepth = 256;

    private static readonly OtioReadOptions SharedDefault = new();

    /// <summary>The options used when a read call does not pass its own: 256 levels and 64 MiB. It is an immutable shared instance; pass a different <see cref="OtioReadOptions"/> to a call, or derive one with <c>Default with { MaxDepth = 64 }</c>.</summary>
    public static OtioReadOptions Default => SharedDefault;

    /// <summary>The deepest object and array nesting accepted. Default 256 (<see cref="DefaultMaxDepth"/>); valid values are 1 to <see cref="MaxSupportedDepth"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. A document nested deeper raises <see cref="OtioException"/> with code <see cref="NestingTooDeepCode"/>.</summary>
    public int MaxDepth
    {
        get => maxDepth;
        init => maxDepth = value is > 0 and <= MaxSupportedDepth
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxDepth), value, $"MaxDepth must be between 1 and {MaxSupportedDepth}.");
    }

    /// <summary>The largest document accepted, in bytes; a document of exactly this size is accepted. Default 64 MiB; valid values are 1 to <see cref="int.MaxValue"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. A larger document raises <see cref="OtioException"/> with code <see cref="DocumentTooLargeCode"/>.</summary>
    public long MaxBytes
    {
        get => maxBytes;
        init => maxBytes = value is > 0 and <= int.MaxValue
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxBytes), value, "MaxBytes must be between 1 and Int32.MaxValue.");
    }

    internal static string TruncatedMessage(string message)
    {
        const int Limit = NativeError.MessageCapacity - 1;
        if (Encoding.UTF8.GetByteCount(message) <= Limit)
        {
            return message;
        }

        var builder = new StringBuilder();
        var bytes = 0;
        foreach (var rune in message.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > Limit)
            {
                break;
            }

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    internal void CheckText(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
        {
            throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
        }

        CheckDepth(new StringReader(json));
    }

    internal string ReadChecked(Stream stream)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, MaxBytes + 1 - buffer.Length))) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes)
            {
                throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
            }
        }

        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (ArgumentException)
        {
            throw new OtioException(1005, "The document is not valid UTF-8.");
        }

        if (text.Contains('\0'))
        {
            throw new OtioException(1005, "The document contains a NUL character.");
        }

        CheckDepth(new StringReader(text));
        return text;
    }

    private void CheckDepth(TextReader reader)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;
        int next;
        while ((next = reader.Read()) >= 0)
        {
            var current = (char)next;
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (current == '\\')
                {
                    escaped = true;
                }
                else if (current == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (current == '"')
            {
                inString = true;
            }
            else if (current is '[' or '{')
            {
                if (++depth > MaxDepth)
                {
                    throw new OtioException(NestingTooDeepCode, $"The document nests deeper than {MaxDepth} levels.");
                }
            }
            else if (current is ']' or '}' && depth > 0)
            {
                depth--;
            }
        }
    }
}
