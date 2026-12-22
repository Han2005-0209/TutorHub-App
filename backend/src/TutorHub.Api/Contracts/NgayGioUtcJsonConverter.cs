using System.Text.Json;
using System.Text.Json.Serialization;

namespace TutorHub.Api.Contracts;

/// <summary>
/// Mọi mốc giờ trong CSDL đều là UTC nhưng EF đọc lên với Kind = Unspecified.
/// Gắn UTC khi ghi JSON để luôn có hậu tố "Z", tránh trình duyệt hiểu nhầm là giờ địa phương.
/// </summary>
public sealed class NgayGioUtcJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime());
}
