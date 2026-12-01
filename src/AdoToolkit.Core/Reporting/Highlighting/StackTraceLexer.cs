using System.Text.RegularExpressions;

namespace AdoToolkit.Core.Reporting.Highlighting;

public static class StackTraceLexer
{
    private static readonly Regex Frame = new("^(?<space>\\s*)(?<keyword>at|à)(?<gap> +)(?<method>[^\\r\\n(]+)(?<open>\\()(?<parameters>[^\\r\\n)]*)(?<close>\\))(?<tail>[^\\r\\n]*)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Location = new("^(?<keyword> +(?:in|dans) +)(?<path>.+):(?<keyword2>line|ligne)(?<gap> +)(?<line>[0-9]+)(?<space> *)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Header = new("^(?<space>\\s*(?:---> )?)(?<type>(?:[\\p{L}_][\\p{L}\\p{N}_.+`]*)?(?:Exception|Error))(?<colon>:)(?<message>.*)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly string[] FrameworkPrefixes = ["System.", "Microsoft.", "NUnit.", "Xunit.", "Microsoft.VisualStudio.TestPlatform."];

    // The lines of a trace that its frames are read from: the frame that matters is near the top.
    internal const int MaximumFrameLines = 64;

    public static IReadOnlyList<CodeToken> Lex(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<CodeToken> result = [];
        bool foundUser = false;
        int start = 0;
        while (start < text.Length)
        {
            int end = start;
            while (end < text.Length && text[end] is not ('\r' or '\n')) end++;
            string line = text[start..end];
            int next = end;
            if (next < text.Length && text[next] == '\r') next++;
            if (next < text.Length && text[next] == '\n') next++;
            List<CodeToken> tokens = [];
            Match frame = Frame.Match(line);
            bool framework = false, firstUser = false;
            if (frame.Success)
            {
                string method = frame.Groups["method"].Value;
                framework = FrameworkPrefixes.Any(prefix => method.StartsWith(prefix, StringComparison.Ordinal));
                firstUser = !framework && !foundUser;
                foundUser |= !framework;
                AddGroup(tokens, frame, "space", CodeTokenKind.Plain);
                AddGroup(tokens, frame, "keyword", CodeTokenKind.Keyword);
                AddGroup(tokens, frame, "gap", CodeTokenKind.Plain);
                Method(tokens, method);
                AddGroup(tokens, frame, "open", CodeTokenKind.Punctuation);
                AddGroup(tokens, frame, "parameters", CodeTokenKind.Parameter);
                AddGroup(tokens, frame, "close", CodeTokenKind.Punctuation);
                Match location = Location.Match(frame.Groups["tail"].Value);
                if (location.Success)
                {
                    AddGroup(tokens, location, "keyword", CodeTokenKind.Keyword);
                    AddGroup(tokens, location, "path", CodeTokenKind.Path);
                    Tokenize.Add(tokens, CodeTokenKind.Punctuation, ":");
                    AddGroup(tokens, location, "keyword2", CodeTokenKind.Keyword);
                    AddGroup(tokens, location, "gap", CodeTokenKind.Plain);
                    AddGroup(tokens, location, "line", CodeTokenKind.Line);
                    AddGroup(tokens, location, "space", CodeTokenKind.Plain);
                }
                else AddGroup(tokens, frame, "tail", CodeTokenKind.Plain);
            }
            else if (IsSeparator(line.Trim())) Tokenize.Add(tokens, CodeTokenKind.Keyword, line);
            else
            {
                Match header = Header.Match(line);
                if (header.Success)
                {
                    AddGroup(tokens, header, "space", CodeTokenKind.Plain);
                    AddGroup(tokens, header, "type", CodeTokenKind.Type);
                    AddGroup(tokens, header, "colon", CodeTokenKind.Punctuation);
                    AddGroup(tokens, header, "message", CodeTokenKind.Plain);
                }
                else Tokenize.WithUrls(tokens, CodeTokenKind.Plain, line);
            }
            Tokenize.Add(tokens, CodeTokenKind.Plain, text[end..next]);
            result.AddRange(tokens.Select(token => new CodeToken
            {
                Kind = token.Kind, Text = token.Text, IsFrameworkFrame = framework, IsFirstUserFrame = firstUser,
            }));
            start = next;
        }
        return result.AsReadOnly();
    }

    // The method of the first frame whose method starts with the prefix, such as a test's root
    // namespace and a dot, or null. Only the first lines are read: the frame that matters is near
    // the top, and a trace can be a megabyte long.
    internal static string? FirstFrame(string text, string prefix, int maximumLines = MaximumFrameLines)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        int start = 0;
        for (int line = 0; line < maximumLines && start < text.Length; line++)
        {
            int end = text.IndexOfAny(['\r', '\n'], start);
            if (end < 0) end = text.Length;
            Match frame = Frame.Match(text[start..end]);
            if (frame.Success && frame.Groups["method"].Value.StartsWith(prefix, StringComparison.Ordinal)) return frame.Groups["method"].Value.TrimEnd();
            start = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
        }
        return null;
    }

    // The frames whose method starts with the prefix, each with its line number when the trace has
    // one, from the first lines of the trace: at most maximumFrames. The keywords of a French trace
    // (à, dans, ligne) read as the English ones, so both languages give the same frames.
    internal static IReadOnlyList<(string Method, int? Line)> Frames(string text, string prefix, int maximumFrames, int maximumLines = MaximumFrameLines)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        List<(string Method, int? Line)> frames = [];
        int start = 0;
        for (int line = 0; line < maximumLines && start < text.Length && frames.Count < maximumFrames; line++)
        {
            int end = text.IndexOfAny(['\r', '\n'], start);
            if (end < 0) end = text.Length;
            Match frame = Frame.Match(text[start..end]);
            if (frame.Success && frame.Groups["method"].Value.StartsWith(prefix, StringComparison.Ordinal))
            {
                Match location = Location.Match(frame.Groups["tail"].Value);
                int? number = location.Success && int.TryParse(location.Groups["line"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                    ? value : null;
                frames.Add((frame.Groups["method"].Value.TrimEnd(), number));
            }
            start = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
        }
        return frames;
    }

    // The method that a frame's code was written in. The compiler's async and iterator state machines,
    // lambdas, local functions and closure classes give way to the method that declares them, so
    // Cart.<OpenAsync>d__4.MoveNext, Cart.<>c__DisplayClass4_0.<OpenAsync>b__0 and
    // Cart.<OpenAsync>g__Wait|4_0 are all Cart.OpenAsync, whatever numbers the compiler gave them,
    // as a runtime that names async frames by their method already shows them.
    internal static string DeclaringMethod(string method)
    {
        ArgumentNullException.ThrowIfNull(method);
        List<string> kept = [];
        int depth = 0, start = 0;
        for (int index = 0; index <= method.Length; index++)
        {
            if (index < method.Length && method[index] is not '.')
            {
                if (method[index] == '<') depth++;
                else if (method[index] == '>') depth = Math.Max(0, depth - 1);
                continue;
            }
            if (index < method.Length && depth > 0) continue;
            string segment = method[start..index];
            start = index + 1;
            if (!segment.StartsWith('<')) { kept.Add(segment); continue; }
            // A closure class, <>c or <>c__DisplayClass4_0, names no method: a later segment does.
            string name = GeneratedName(segment);
            if (name.Length == 0) continue;
            kept.Add(name);
            break;
        }
        return string.Join('.', kept);
    }

    // The source name inside a compiler name: OpenAsync in <OpenAsync>d__4, and in <<OpenAsync>b__0>d.
    // Each '<' of the leading run opens a level, and the name is what the innermost one holds. A
    // segment whose outermost level does not close is no compiler name; once it closes, every level
    // inside it does. Two passes, however deep the levels: a listed trace is remote text.
    private static string GeneratedName(string segment)
    {
        int levels = 0;
        while (levels < segment.Length && segment[levels] == '<') levels++;
        return levels == 0 || Close(segment, 0) < 0 ? segment : segment[levels..Close(segment, levels - 1)];
    }

    // The index of the '>' that closes the '<' at start, or -1.
    private static int Close(string segment, int start)
    {
        int depth = 0;
        for (int index = start; index < segment.Length; index++)
        {
            if (segment[index] == '<') depth++;
            else if (segment[index] == '>' && --depth == 0) return index;
        }
        return -1;
    }

    private static void AddGroup(List<CodeToken> tokens, Match match, string group, CodeTokenKind kind) =>
        Tokenize.WithUrls(tokens, kind, match.Groups[group].Value);

    private static bool IsSeparator(string line) => line is
        "--- End of inner exception stack trace ---" or "--- End of stack trace from previous location ---" or
        "--- Fin de la trace de la pile d'exception interne ---" or "--- Fin de la trace de la pile à partir de l'emplacement précédent ---" or
        "--- Fin de la trace de la pile d’exception interne ---" or "--- Fin de la trace de la pile à partir de l’emplacement précédent ---";

    private static void Method(List<CodeToken> tokens, string method)
    {
        List<int> dots = [];
        int depth = 0;
        for (int i = 0; i < method.Length; i++)
        {
            if (method[i] is '<' or '[') depth++;
            else if (method[i] is '>' or ']') depth = Math.Max(0, depth - 1);
            else if (method[i] == '.' && depth == 0) dots.Add(i);
        }
        // Constructors are named .ctor and .cctor, so the frame reads Cart..ctor(): the second
        // of the two adjacent dots belongs to the method name.
        if (dots.Count > 1 && dots[^1] == dots[^2] + 1) dots.RemoveAt(dots.Count - 1);
        int methodStart = dots.Count > 0 ? dots[^1] + 1 : 0;
        int typeStart = dots.Count > 1 ? dots[^2] + 1 : 0;
        // Runtime async state machines are nested types: Cart.<Run>d__1.MoveNext().
        if (dots.Count > 2 && method[typeStart] == '<') typeStart = dots[^3] + 1;
        Tokenize.Add(tokens, CodeTokenKind.Namespace, method[..typeStart]);
        Tokenize.Add(tokens, CodeTokenKind.Type, method[typeStart..methodStart]);
        Tokenize.Add(tokens, CodeTokenKind.Method, method[methodStart..]);
    }
}
