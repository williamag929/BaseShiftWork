using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShiftWork.Api.Helpers
{
    /// <summary>PostgreSQL refuses the character \0 in text. Nobody types it, so it is dropped on the way in.</summary>
    public class CleanTextJsonConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString()?.Replace("\0", string.Empty);

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);

        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString()!.Replace("\0", string.Empty);

        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WritePropertyName(value);
    }
}
