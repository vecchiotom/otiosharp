using System.Text;

namespace OtioSharp;

/// <summary>Limits applied to untrusted text before it reaches the native parser.</summary>
public sealed record OtioReadOptions
{
    public const int NestingTooDeepCode = 7;
    public const int DocumentTooLargeCode = 8;

    private static OtioReadOptions current = new();

    /// <summary>The options used when a read call does not pass its own. Defaults to 256 levels and 64 MiB.</summary>
    public static OtioReadOptions Default
    {
        get => Volatile.Read(ref current);
        set => Volatile.Write(ref current, value ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <summary>The deepest object and array nesting accepted.</summary>
    public int MaxDepth { get; init; } = 256;

    /// <summary>The largest document accepted, in bytes.</summary>
    public long MaxBytes { get; init; } = 64L * 1024 * 1024;

    internal void CheckText(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
        {
            throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
        }

        CheckDepth(new StringReader(json));
    }

    internal void CheckFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return;
        }

        if (info.Length > MaxBytes)
        {
            throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
        }

        using var reader = new StreamReader(path, Encoding.UTF8);
        CheckDepth(reader);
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
