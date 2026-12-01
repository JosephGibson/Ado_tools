namespace AdoToolkit.Core.Reporting.Errors;

// Reads the form of one error message. Past MSTest's wrapper line, the catalog is tried, then the
// default messages of the runtime, then the tokenized key line. The rules come last and win: a line
// they match joins the rule's error, and keeps the parts the reading found, so that it shows as the
// server wrote it.
internal static class ErrorForms
{
    // The messages that the runtime gives these exceptions by default, which say nothing that the type
    // and the frame do not: CoreLib and System.Linq of .NET 10.0.11, mscorlib and System.Core of .NET
    // Framework 4.8, which write them alike in English. A type can have several, so the text is part of
    // the key. A custom message is not among them and stays part of the form.
    private static readonly HashSet<(string Type, string Text)> DefaultMessages =
    [
        ("nullreferenceexception", "object reference not set to an instance of an object."),
        ("indexoutofrangeexception", "index was outside the bounds of the array."),
        ("dividebyzeroexception", "attempted to divide by zero."),
        ("operationcanceledexception", "the operation was canceled."),
        ("taskcanceledexception", "a task was canceled."),
        // System.Linq: NoElements, NoMatch, MoreThanOneElement, MoreThanOneMatch.
        ("invalidoperationexception", "sequence contains no elements"),
        ("invalidoperationexception", "sequence contains no matching element"),
        ("invalidoperationexception", "sequence contains more than one element"),
        ("invalidoperationexception", "sequence contains more than one matching element"),
        // InvalidOperation_EnumFailedVersion, InvalidOperation_NoValue, Arg_InvalidOperationException.
        ("invalidoperationexception", "collection was modified; enumeration operation may not execute."),
        ("invalidoperationexception", "nullable object must have a value."),
        ("invalidoperationexception", "operation is not valid due to the current state of the object."),
        // Arg_KeyNotFound, Arg_TimeoutException, Arg_InvalidCastException, ObjectDisposed_Generic,
        // Format_InvalidString.
        ("keynotfoundexception", "the given key was not present in the dictionary."),
        ("timeoutexception", "the operation has timed out."),
        ("invalidcastexception", "specified cast is not valid."),
        ("objectdisposedexception", "cannot access a disposed object."),
        ("formatexception", "input string was not in a correct format."),
    ];

    // The form of the message's lines, and the language that its framework text shows: the
    // template's, else that of MSTest's wrapper. frame is the test's own first frame, which tells
    // apart forms that hold no identifying text; whole says that the lines are the whole message.
    internal static (ErrorSignature Form, ErrorLanguage Evidence) Read(IReadOnlyList<string> scanned, string? frame, IReadOnlyList<ErrorRule> rules, bool whole = true)
    {
        ArgumentNullException.ThrowIfNull(scanned);
        ArgumentNullException.ThrowIfNull(rules);
        if (scanned.Count == 0) throw new ArgumentException(null, nameof(scanned));
        ErrorLines original = new(scanned);
        // The error that a wrapper names, as the lines of its own.
        ErrorTemplates.Reading reading = ErrorTemplates.Read(original, whole);
        ErrorLines lines = reading.Lines;
        int start = reading.Start;
        (string? prefixType, int prefixLength) = ErrorText.Prefix(lines.Lines[start]);
        TemplateMatch? match = ErrorTemplates.Match(lines, start);
        ErrorSignature form = Template(match, frame) ?? Default(lines, start, prefixType, prefixLength, frame) ?? Text(lines, start);
        // The type that a heading shows apart must open the line the form shows.
        if (prefixType is not null && !form.Line.StartsWith(lines.Lines[start][..prefixLength], StringComparison.Ordinal)) (prefixType, prefixLength) = (null, 0);
        // What wraps the error shows after it, with a setup method as a value.
        IReadOnlyList<ErrorPart> parts = reading.Context.Count == 0 ? form.Parts : [.. form.Parts, new ErrorPart(" · ", -1), .. reading.Context];
        form = new ErrorSignature
        {
            Key = form.Key, FramelessKey = form.FramelessKey, Layout = form.Layout, Parts = parts, TemplateId = form.TemplateId,
            Language = form.Language, IsLocated = form.IsLocated, IsLocatable = form.IsLocatable, PrefixType = prefixType, PrefixLength = prefixLength,
        };
        ErrorLanguage evidence = form.Language != ErrorLanguage.Neutral ? form.Language : reading.Language ?? ErrorLanguage.Neutral;
        IReadOnlyList<string> candidates = Candidates(original, lines, start, reading.Outer, match?.Target);
        for (int index = 0; index < rules.Count; index++)
        {
            if (!rules[index].Matches(candidates)) continue;
            // A rule's matches are one form, whatever they say, keyed by the rule alone.
            string key = "R|" + rules[index].Key;
            return (new ErrorSignature
            {
                Key = key, FramelessKey = key, Layout = form.Layout, Parts = form.Parts, TemplateId = form.TemplateId, Language = form.Language,
                Rule = rules[index], PrefixType = prefixType, PrefixLength = prefixLength,
            }, evidence);
        }
        return (form, evidence);
    }

    private static ErrorSignature? Template(TemplateMatch? match, string? frame)
    {
        if (match is null) return null;
        string key = "T|" + match.Id + "|" + string.Join('\u001f', match.Identity);
        bool located = match.IsLocated && frame is not null;
        return new ErrorSignature
        {
            Key = located ? key + "|@" + frame : key, FramelessKey = key, Layout = "T|" + match.Id, Parts = match.Parts, TemplateId = match.Id,
            Language = match.Language, IsLocated = located, IsLocatable = match.IsLocated,
        };
    }

    private static ErrorSignature? Default(ErrorLines lines, int start, string? prefixType, int prefixLength, string? frame)
    {
        if (prefixType is null) return null;
        string type = FoldedText.Of(prefixType).Text;
        int dot = type.LastIndexOf('.');
        string message = FoldedText.Of(lines.Lines[start][prefixLength..]).Text;
        if (!DefaultMessages.Contains((dot >= 0 ? type[(dot + 1)..] : type, message))) return null;
        (string layout, IReadOnlyList<ErrorPart> parts) = ErrorText.Tokenize(lines.Folded(start));
        string key = "D|" + type + "|" + message;
        return new ErrorSignature
        {
            Key = frame is null ? key : key + "|@" + frame, FramelessKey = key, Layout = "X|" + layout, Parts = parts, IsLocated = frame is not null,
            IsLocatable = true,
        };
    }

    // The folded lines that a rule is tried on in a message (Candidates), for a pattern that is tried
    // as a rule's are, such as one of reporting.knownIssues.
    internal static IReadOnlyList<string> RuleLines(IReadOnlyList<string> scanned, bool whole = true)
    {
        ArgumentNullException.ThrowIfNull(scanned);
        if (scanned.Count == 0) return [];
        ErrorLines original = new(scanned);
        ErrorTemplates.Reading reading = ErrorTemplates.Read(original, whole);
        return Candidates(original, reading.Lines, reading.Start, reading.Outer, ErrorTemplates.Match(reading.Lines, reading.Start)?.Target);
    }

    private static ErrorSignature Text(ErrorLines lines, int start)
    {
        (string key, IReadOnlyList<ErrorPart> parts) = ErrorText.Tokenize(lines.Folded(start));
        key = "X|" + ErrorText.KeyWithTypeColon(key);
        return new ErrorSignature { Key = key, FramelessKey = key, Layout = key, Parts = parts };
    }

    // The folded lines a rule is tried on, each also without its leading "Type:": the key line and the
    // first line of the error that a wrapper or a container names, the key line before a container was
    // read through, the message's own first line, each inner exception of every line, and the call-log
    // entry that a Playwright template read as its target. An inner exception follows " ---> " inside a
    // line (MSTest's text, and Exception.ToString in .NET Framework 4.8), or starts a line after "--->"
    // (Exception.ToString in .NET 10), "---->" (NUnit 3.14.0 and 4.6.1) or one "----" a level
    // (xunit.v3.common 4.0.1).
    private static List<string> Candidates(ErrorLines original, ErrorLines lines, int start, string? outer, string? target)
    {
        List<string> candidates = [];
        void Add(string line)
        {
            string folded = FoldedText.Of(line).Text;
            if (folded.Length == 0) return;
            if (!candidates.Contains(folded, StringComparer.Ordinal)) candidates.Add(folded);
            (string? type, int length) = ErrorText.Prefix(line);
            if (type is not null) Add(line[length..]);
        }
        Add(lines.Lines[start]);
        Add(lines.Lines[0]);
        if (outer is not null) Add(outer);
        Add(original.Lines[0]);
        foreach (string line in lines.Lines.Concat(original.Lines))
        {
            string text = line;
            if (ErrorText.InnerMark(text) is int mark and > 0) Add(text = text[mark..]);
            for (int at = text.IndexOf(InnerSeparator, StringComparison.Ordinal); at >= 0;)
            {
                int next = text.IndexOf(InnerSeparator, at + InnerSeparator.Length, StringComparison.Ordinal);
                Add(next < 0 ? text[(at + InnerSeparator.Length)..] : text[(at + InnerSeparator.Length)..next]);
                at = next;
            }
        }
        if (target is not null) Add(target);
        return candidates;
    }

    private const string InnerSeparator = " ---> ";
}
