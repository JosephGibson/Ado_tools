using System.Text.Json;
using System.Text.Json.Serialization;

namespace AdoToolkit.Core.TestRuns;

// A string that the toolkit can do without: any other value, or a string that cannot be read, such
// as an escaped half of a surrogate pair, reads as none instead of failing the whole response, whose
// other fields stay strict. The serializer reads a converter's whole value before calling it, but
// a response read as a stream comes in blocks, and Skip refuses any block that is not the last one:
// TrySkip skips the value that is already there.
internal sealed class LenientStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => ReadString(ref reader);

    internal static string? ReadString(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String) return reader.TrySkip() ? null : throw new JsonException();
        try { return reader.GetString(); }
        catch (InvalidOperationException) { return null; }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
