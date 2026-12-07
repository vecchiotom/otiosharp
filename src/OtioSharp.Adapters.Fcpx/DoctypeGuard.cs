// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Fcpx;

internal sealed class DoctypeGuard(TextReader inner) : TextReader
{
    private enum State
    {
        Outside,
        AfterLessThan,
        AfterBang,
        Comment,
        ProcessingInstruction,
        DoctypeKeyword,
        BeforeName,
        InName,
        AfterName,
        Done,
    }

    private const string DoctypeWord = "DOCTYPE";

    private State state = State.Outside;
    private int matched;
    private int dashes;
    private char previous;

    public override int Peek() => inner.Peek();

    public override int Read()
    {
        var value = inner.Read();
        if (value >= 0)
        {
            Scan((char)value);
        }

        return value;
    }

    public override int Read(char[] buffer, int index, int count)
    {
        var read = inner.Read(buffer, index, count);
        for (var offset = 0; offset < read && state != State.Done; offset++)
        {
            Scan(buffer[index + offset]);
        }

        return read;
    }

    public override int Read(Span<char> buffer)
    {
        var read = inner.Read(buffer);
        for (var offset = 0; offset < read && state != State.Done; offset++)
        {
            Scan(buffer[offset]);
        }

        return read;
    }

    private static FcpxSecurityException Refused() =>
        new("dtd-refused", "A DOCTYPE with an internal subset or an external identifier is not accepted: entities and external DTDs are never processed.");

    private void Scan(char character)
    {
        switch (state)
        {
            case State.Done:
                break;
            case State.Outside:
                if (character == '<')
                {
                    state = State.AfterLessThan;
                }

                break;
            case State.AfterLessThan:
                if (character == '?')
                {
                    state = State.ProcessingInstruction;
                    previous = '\0';
                }
                else if (character == '!')
                {
                    state = State.AfterBang;
                    matched = 0;
                    dashes = 0;
                }
                else
                {
                    state = State.Done;
                }

                break;
            case State.ProcessingInstruction:
                if (previous == '?' && character == '>')
                {
                    state = State.Outside;
                }

                previous = character;
                break;
            case State.AfterBang:
                if (character == '-' && matched == 0)
                {
                    dashes++;
                    if (dashes == 2)
                    {
                        state = State.Comment;
                        dashes = 0;
                    }
                }
                else if (dashes == 0 && character == DoctypeWord[matched])
                {
                    matched++;
                    if (matched == DoctypeWord.Length)
                    {
                        state = State.DoctypeKeyword;
                    }
                }
                else
                {
                    state = State.Done;
                }

                break;
            case State.Comment:
                dashes = character == '-' ? dashes + 1 : (dashes >= 2 && character == '>' ? -1 : 0);
                if (dashes == -1)
                {
                    state = State.Outside;
                    dashes = 0;
                }

                break;
            case State.DoctypeKeyword:
            case State.BeforeName:
                if (IsSpace(character))
                {
                    state = State.BeforeName;
                }
                else if (state == State.BeforeName && IsNameCharacter(character))
                {
                    state = State.InName;
                }
                else
                {
                    throw Refused();
                }

                break;
            case State.InName:
                if (IsSpace(character))
                {
                    state = State.AfterName;
                }
                else if (character == '>')
                {
                    state = State.Outside;
                }
                else if (!IsNameCharacter(character))
                {
                    throw Refused();
                }

                break;
            case State.AfterName:
                if (character == '>')
                {
                    state = State.Outside;
                }
                else if (!IsSpace(character))
                {
                    throw Refused();
                }

                break;
        }
    }

    private static bool IsSpace(char character) => character is ' ' or '\t' or '\r' or '\n';

    private static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.' or ':';
}
