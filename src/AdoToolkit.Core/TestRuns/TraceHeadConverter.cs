using System.Text.Json;
using System.Text.Json.Serialization;
using AdoToolkit.Core.Reporting.Highlighting;

namespace AdoToolkit.Core.TestRuns;

// The head of a listed stack trace: the lines that a record's frame is read from, and at most
// MaximumCharacters of them, never inside a surrogate pair. A listing of a large outage then holds
// no trace whole until its records are made. Read leniently, as LenientStringConverter reads.
internal sealed class TraceHeadConverter : JsonConverter<string>
{
    // The lines that StackTraceLexer reads, at 1,024 characters each.
    internal const int MaximumCharacters = StackTraceLexer.MaximumFrameLines * 1024;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        LenientStringConverter.ReadString(ref reader) is { } trace ? Head(trace) : null;

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);

    // The first lines, as StackTraceLexer counts them: CR LF, CR or LF ends one.
    internal static string Head(string trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        int position = 0;
        for (int line = 0; line < StackTraceLexer.MaximumFrameLines && position < trace.Length; line++)
        {
            int end = trace.IndexOfAny(['\r', '\n'], position);
            if (end < 0) { position = trace.Length; break; }
            position = end + (trace[end] == '\r' && end + 1 < trace.Length && trace[end + 1] == '\n' ? 2 : 1);
        }
        int length = Math.Min(position, MaximumCharacters);
        if (length < trace.Length && length > 0 && char.IsHighSurrogate(trace[length - 1])) length--;
        // The line break that ends the last line kept belongs to the line after it.
        return length < trace.Length ? trace[..length].TrimEnd('\r', '\n') : trace;
    }
}
