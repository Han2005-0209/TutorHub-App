using System.Text.Encodings.Web;
using System.Text.Json;

namespace TutorHub.Infrastructure.Services;

/// <summary>Đổi giá trị ghi nhật ký sang JSON giữ nguyên dấu tiếng Việt để không vượt độ dài cột.</summary>
internal static class NhatKyJson
{
    private static readonly JsonSerializerOptions TuyChon = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Tao(object giaTri) => JsonSerializer.Serialize(giaTri, TuyChon);

    public static string? Cat(string? vanBan) => vanBan is { Length: > 300 } ? vanBan[..300] + "…" : vanBan;
}
