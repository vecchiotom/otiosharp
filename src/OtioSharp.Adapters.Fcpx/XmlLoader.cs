// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Text;
using System.Xml;

namespace OtioSharp.Adapters.Fcpx;

internal static class XmlLoader
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    internal static XElem LoadString(string text, FcpxReadOptions options)
    {
        if ((long)text.Length * 3 > options.MaxBytes && Encoding.UTF8.GetByteCount(text) > options.MaxBytes)
        {
            throw TooLarge(options);
        }

        return Load(new StringReader(text), options);
    }

    internal static XElem LoadStream(Stream stream, FcpxReadOptions options)
    {
        try
        {
            if (stream.CanSeek && stream.Length - stream.Position > options.MaxBytes)
            {
                throw TooLarge(options);
            }
        }
        catch (Exception error) when (error is ObjectDisposedException or NotSupportedException)
        {
            throw new FcpxParseException("io-error", "The input could not be read: " + Text.Truncate(error.Message), error);
        }

        var bounded = new BoundedStream(stream, options);
        using var reader = new StreamReader(bounded, new UTF8Encoding(false, true), true, 16 * 1024, true);
        return Load(reader, options);
    }

    internal static FcpxLimitException TooLarge(FcpxReadOptions options) =>
        new("input-too-large", $"The input is larger than the limit of {options.MaxBytes} bytes.");

    private static XElem Load(TextReader text, FcpxReadOptions options)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = options.MaxBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CheckCharacters = true,
            CloseInput = false,
        };

        try
        {
            using var reader = XmlReader.Create(new DoctypeGuard(text), settings);
            return Build(reader, options);
        }
        catch (XmlException error)
        {
            throw new FcpxParseException("malformed-xml", "The XML is not well formed: " + Text.Truncate(error.Message), error);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or NotSupportedException)
        {
            throw new FcpxParseException("io-error", "The input could not be read: " + Text.Truncate(error.Message), error);
        }
        catch (DecoderFallbackException error)
        {
            throw new FcpxParseException("invalid-encoding", "The input is not valid UTF-8.", error);
        }
    }

    private static XElem Build(XmlReader reader, FcpxReadOptions options)
    {
        var names = new Dictionary<(string, string), string>();
        XElem? root = null;
        XElem? current = null;
        StringBuilder? pendingText = null;
        var elements = 0;
        var attributes = 0;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.XmlDeclaration:
                    CheckEncoding(reader.GetAttribute("encoding"));
                    break;
                case XmlNodeType.DocumentType:
                    throw new FcpxSecurityException("dtd-refused", "A DOCTYPE declaration is not accepted.");
                case XmlNodeType.Element:
                    FinishText(current, ref pendingText);
                    if (reader.Depth >= options.MaxDepth)
                    {
                        throw new FcpxLimitException("too-deep", $"Elements nest deeper than the limit of {options.MaxDepth}.");
                    }

                    if (++elements > options.MaxElements)
                    {
                        throw new FcpxLimitException("too-many-elements", $"The document has more than {options.MaxElements} elements.");
                    }

                    var element = new XElem(QualifiedName(reader, options, names), current);
                    ReadAttributes(reader, element, options, names, ref attributes);
                    current?.Append(element);
                    root ??= element;
                    if (!reader.IsEmptyElement)
                    {
                        current = element;
                    }

                    break;
                case XmlNodeType.EndElement:
                    FinishText(current, ref pendingText);
                    current = current?.Parent;
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (current is not null && current.Children.Count == 0)
                    {
                        pendingText ??= new StringBuilder();
                        pendingText.Append(reader.Value);
                        if (pendingText.Length > options.MaxTextLength)
                        {
                            throw new FcpxLimitException("text-too-long", $"Text content is longer than the limit of {options.MaxTextLength} characters.");
                        }
                    }

                    break;
            }
        }

        return root ?? throw new FcpxParseException("malformed-xml", "The document has no root element.");
    }

    private static void FinishText(XElem? element, ref StringBuilder? pending)
    {
        if (element is not null && pending is { Length: > 0 } && element.Children.Count == 0 && element.Text is null)
        {
            element.Text = pending.ToString();
        }

        pending = null;
    }

    private const string DeclaredUriMarker = "\0declared-uri";

    private static void ReadAttributes(XmlReader reader, XElem element, FcpxReadOptions options, Dictionary<(string, string), string> names, ref int total)
    {
        if (!reader.HasAttributes)
        {
            return;
        }

        if (reader.AttributeCount > options.MaxAttributesPerElement + 16)
        {
            throw new FcpxLimitException("too-many-attributes", $"An element has more than {options.MaxAttributesPerElement} attributes.");
        }

        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI == XmlnsNamespace)
            {
                if (reader.Value.Length > options.MaxAttributeLength)
                {
                    throw new FcpxLimitException("attribute-too-long", $"An attribute value is longer than the limit of {options.MaxAttributeLength} characters.");
                }

                if (++total > options.MaxAttributes)
                {
                    throw new FcpxLimitException("too-many-attributes", $"The document has more than {options.MaxAttributes} attributes.");
                }

                QualifiedName(reader, options, names);
                DeclaredUri(reader.Value, options, names);
                continue;
            }

            var name = QualifiedName(reader, options, names);
            if (reader.Value.Length > options.MaxAttributeLength)
            {
                throw new FcpxLimitException("attribute-too-long", $"An attribute value is longer than the limit of {options.MaxAttributeLength} characters.");
            }

            if (element.Attributes.Count >= options.MaxAttributesPerElement)
            {
                throw new FcpxLimitException("too-many-attributes", $"An element has more than {options.MaxAttributesPerElement} attributes.");
            }

            if (++total > options.MaxAttributes)
            {
                throw new FcpxLimitException("too-many-attributes", $"The document has more than {options.MaxAttributes} attributes.");
            }

            element.Attributes.Add(new KeyValuePair<string, string>(name, reader.Value));
        }

        reader.MoveToElement();
    }

    private static void DeclaredUri(string uri, FcpxReadOptions options, Dictionary<(string, string), string> names)
    {
        var key = (DeclaredUriMarker, uri);
        if (names.ContainsKey(key))
        {
            return;
        }

        if (uri.Length > options.MaxNameLength)
        {
            throw new FcpxLimitException("name-too-long", $"A namespace name is longer than the limit of {options.MaxNameLength} characters.");
        }

        if (names.Count >= options.MaxDistinctNames)
        {
            throw new FcpxLimitException("too-many-names", $"The document uses more than {options.MaxDistinctNames} distinct element, attribute and namespace names.");
        }

        names[key] = uri;
    }

    private static string QualifiedName(XmlReader reader, FcpxReadOptions options, Dictionary<(string, string), string> names)
    {
        var key = (reader.NamespaceURI, reader.LocalName);
        if (names.TryGetValue(key, out var known))
        {
            return known;
        }

        if (reader.LocalName.Length > options.MaxNameLength || reader.NamespaceURI.Length > options.MaxNameLength)
        {
            throw new FcpxLimitException("name-too-long", $"A name is longer than the limit of {options.MaxNameLength} characters.");
        }

        if (names.Count >= options.MaxDistinctNames)
        {
            throw new FcpxLimitException("too-many-names", $"The document uses more than {options.MaxDistinctNames} distinct element and attribute names.");
        }

        var name = reader.NamespaceURI.Length == 0 ? reader.LocalName : "{" + reader.NamespaceURI + "}" + reader.LocalName;
        names[key] = name;
        return name;
    }

    private static void CheckEncoding(string? declared)
    {
        if (declared is null)
        {
            return;
        }

        if (!declared.Equals("utf-8", StringComparison.OrdinalIgnoreCase) && !declared.Equals("utf-16", StringComparison.OrdinalIgnoreCase))
        {
            throw new FcpxParseException("unsupported-encoding", $"The declared encoding '{Text.Truncate(declared)}' is not supported; use UTF-8.");
        }
    }

    private sealed class BoundedStream(Stream inner, FcpxReadOptions options) : Stream
    {
        private long total;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            total += read;
            if (total > options.MaxBytes)
            {
                throw TooLarge(options);
            }

            return read;
        }
    }
}
