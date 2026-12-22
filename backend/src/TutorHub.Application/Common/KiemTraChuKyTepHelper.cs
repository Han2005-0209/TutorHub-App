namespace TutorHub.Application.Common;

/// <summary>
/// Kiểm tra chữ ký byte đầu tệp (magic bytes) để ngăn tải tệp giả mạo phần mở rộng (polyglot/MIME spoofing).
/// Hỗ trợ JPEG, PNG, WebP và PDF; tự động tua lại vị trí đọc ban đầu của Stream nếu hỗ trợ Seek.
/// </summary>
public static class KiemTraChuKyTepHelper
{
    public static void BatBuocChuKyTepHopLe(Stream stream, string extension, bool choPhepPdf)
    {
        if (stream is null || !stream.CanRead)
        {
            throw new LoiUngDungException("LOAI_TEP_KHONG_HOP_LE", "Không thể đọc nội dung tệp tải lên.", 400);
        }

        if (!stream.CanSeek)
        {
            return;
        }

        var viTriGoc = stream.Position;
        var header = new byte[12];
        var daDoc = stream.Read(header, 0, header.Length);
        stream.Position = viTriGoc;

        var ext = (extension ?? string.Empty).Trim().ToLowerInvariant();
        var hopLe = ext switch
        {
            ".jpg" or ".jpeg" => daDoc >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => daDoc >= 8 &&
                      header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                      header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" => daDoc >= 12 &&
                       header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                       header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            ".pdf" when choPhepPdf => daDoc >= 5 &&
                                      header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 &&
                                      header[3] == 0x46 && header[4] == 0x2D,
            _ => false
        };

        if (!hopLe)
        {
            var loaiChoPhep = choPhepPdf ? "PDF, JPG, PNG hoặc WebP" : "JPG, PNG hoặc WebP";
            throw new LoiUngDungException(
                "LOAI_TEP_KHONG_HOP_LE",
                $"Nội dung tệp không khớp với định dạng {loaiChoPhep} hợp lệ.",
                415);
        }
    }
}
