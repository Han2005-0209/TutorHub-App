using System.Text.RegularExpressions;

namespace TutorHub.Application.Common;

public static class SoDienThoaiVietNam
{
    /// <summary>Bỏ dấu cách, chấm, gạch rồi kiểm tra định dạng. Trả về null khi để trống mà không bắt buộc.</summary>
    public static string? ChuanHoa(string? soDienThoai, bool batBuoc)
    {
        var so = Regex.Replace(soDienThoai ?? string.Empty, @"[\s.\-]", string.Empty);
        if (so.Length == 0 && !batBuoc)
        {
            return null;
        }

        if (!Regex.IsMatch(so, @"^(0|\+84)[0-9]{9}$"))
        {
            throw new LoiUngDungException(
                "DU_LIEU_KHONG_HOP_LE",
                batBuoc
                    ? "Gia sư cần nhập số điện thoại hợp lệ, ví dụ 0901234567."
                    : "Số điện thoại chưa đúng, ví dụ 0901234567.",
                400);
        }

        return so;
    }
}
